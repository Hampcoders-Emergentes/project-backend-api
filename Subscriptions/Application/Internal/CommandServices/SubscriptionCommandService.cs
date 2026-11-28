using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Repository;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Services;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using MediatR;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.Subscriptions.Application.Internal.CommandServices;

public class SubscriptionCommandService(
    ISubscriptionRepository subscriptionRepository,
    IPaymentProvider paymentProvider,
    ExternalIamService externalIamService,
    ISubscriptionProfileResolver profileResolver,
    SubscriptionPlanPriceResolver priceResolver,
    IOptions<SubscriptionSettings> settings,
    IUnitOfWork unitOfWork) : ISubscriptionCommandService
{
    public async Task<Subscription> Handle(CreateSubscriptionCommand command)
    {
        if (await subscriptionRepository.ExistsByProfileIdAsync(command.ProfileId))
            throw new StateConflictException($"Subscription already exists for profile {command.ProfileId}.", ErrorCodes.SubscriptionStateConflict);

        var email = await externalIamService.GetUserEmailAsync(command.UserId.Value);
        var name = await profileResolver.ResolveProfileFullNameAsync(command.UserId.Value)
                   ?? email.Split('@')[0];

        var externalCustomerId = await paymentProvider.CreateCustomerAsync(
            email, name, new Dictionary<string, string>
            {
                ["userId"] = command.UserId.Value,
                ["profileId"] = command.ProfileId.Value
            }.AsReadOnly());

        var subscription = Subscription.Initialize(
            command.UserId,
            command.ProfileId,
            StripeCustomerId.From(externalCustomerId.Value));

        await subscriptionRepository.AddAsync(subscription);
        await unitOfWork.CompleteAsync();

        return subscription;
    }

    public async Task<InitiateCheckoutResult> Handle(InitiateCheckoutCommand command)
    {
        var subscription = await subscriptionRepository.FindByProfileIdOrFailAsync(command.ProfileId);
        var planType = PlanType.From(command.PlanType);
        var billingCycle = BillingCycle.From(command.BillingCycle);

        // Validate the plan and the subscription's state before anything is created in Stripe.
        var priceId = priceResolver.ResolvePriceId(planType, billingCycle);
        subscription.EnsureCanCheckout();

        var metadata = new Dictionary<string, string>
        {
            ["profileId"] = command.ProfileId,
            ["planType"] = command.PlanType,
            ["billingCycle"] = command.BillingCycle
        }.AsReadOnly();

        var result = await paymentProvider.CreateCheckoutSessionAsync(
            new ExternalCustomerId(subscription.StripeCustomerId.Value),
            priceId,
            command.SuccessUrl,
            command.CancelUrl,
            metadata);

        subscription.InitiateCheckout(billingCycle, StripeCheckoutSessionId.From(result.SessionId));

        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();

        return new InitiateCheckoutResult(result.CheckoutUrl, result.SessionId);
    }

    public async Task<Subscription?> Handle(ActivateSubscriptionCommand command)
    {
        var subscription = await subscriptionRepository.FindByStripeCustomerIdOrFailAsync(command.StripeCustomerId);

        if (subscription.HasPaymentWithInvoice(command.StripeInvoiceId))
            return null;

        subscription.Activate(
            StripeSubscriptionId.From(command.StripeSubscriptionId),
            BillingCycle.From(command.BillingCycle),
            BillingPeriod.Of(command.PeriodStart, command.PeriodEnd));

        var paymentRecord = PaymentRecord.Create(
            subscription.SubscriptionId,
            StripeInvoiceId.From(command.StripeInvoiceId),
            Money.Of(command.AmountPaid, command.Currency),
            PaymentStatus.Succeeded,
            DateTime.UtcNow);

        subscription.AddPaymentRecord(paymentRecord);
        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();

        return subscription;
    }

    public async Task<Subscription?> Handle(RecordSuccessfulRenewalCommand command)
    {
        var subscription = await subscriptionRepository.FindByStripeSubscriptionIdOrFailAsync(command.StripeSubscriptionId);

        if (subscription.HasPaymentWithInvoice(command.StripeInvoiceId))
            return null;

        subscription.RecordRenewal(
            BillingPeriod.Of(command.NewPeriodStart, command.NewPeriodEnd),
            StripeInvoiceId.From(command.StripeInvoiceId));

        var paymentRecord = PaymentRecord.Create(
            subscription.SubscriptionId,
            StripeInvoiceId.From(command.StripeInvoiceId),
            Money.Of(command.AmountPaid, command.Currency),
            PaymentStatus.Succeeded,
            DateTime.UtcNow);

        subscription.AddPaymentRecord(paymentRecord);
        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();

        return subscription;
    }

    public async Task<Subscription> Handle(StartGracePeriodCommand command)
    {
        var subscription = await subscriptionRepository.FindByStripeSubscriptionIdOrFailAsync(command.StripeSubscriptionId);

        subscription.StartGracePeriod(
            StripeInvoiceId.From(command.StripeInvoiceId),
            command.FailedAt);

        var paymentRecord = PaymentRecord.Create(
            subscription.SubscriptionId,
            StripeInvoiceId.From(command.StripeInvoiceId),
            Money.Of(command.AmountDue, command.Currency),
            PaymentStatus.Failed,
            command.FailedAt);

        subscription.AddPaymentRecord(paymentRecord);
        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();

        return subscription;
    }

    public async Task<Subscription> Handle(DegradeSubscriptionCommand command)
    {
        var subscription = await subscriptionRepository.FindByStripeSubscriptionIdOrFailAsync(command.StripeSubscriptionId);

        subscription.Degrade(
            DegradationReason.From(command.Reason),
            command.DegradedAt);

        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();

        return subscription;
    }

    public async Task<Subscription> Handle(CancelSubscriptionCommand command)
    {
        var subscription = await subscriptionRepository.FindByProfileIdOrFailAsync(command.ProfileId);

        if (subscription.StripeSubscriptionId is not null)
        {
            await paymentProvider.CancelSubscriptionAsync(subscription.StripeSubscriptionId.Value, true);
        }

        subscription.ScheduleCancellation(command.Reason, DateTime.UtcNow);

        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();

        return subscription;
    }

    public async Task<Subscription> Handle(UpdateBillingCycleCommand command)
    {
        var subscription = await subscriptionRepository.FindByStripeSubscriptionIdOrFailAsync(command.StripeSubscriptionId);

        subscription.UpdateBillingCycle(
            BillingCycle.From(command.NewBillingCycle),
            BillingPeriod.Of(command.NewPeriodStart, command.NewPeriodEnd));

        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();

        return subscription;
    }

    public async Task<Subscription> Handle(SyncStripeSubscriptionCommand command)
    {
        var subscription = await subscriptionRepository.FindByStripeSubscriptionIdOrFailAsync(command.StripeSubscriptionId);
        var period = command.PeriodStart is { } start && command.PeriodEnd is { } end && end > start ? BillingPeriod.Of(start, end) : null;
        subscription.SyncFromProvider(command.BillingCycle is null ? null : BillingCycle.From(command.BillingCycle), period,
            command.CancelAtPeriodEnd, DateTime.UtcNow);
        subscriptionRepository.Update(subscription);
        await unitOfWork.CompleteAsync();
        return subscription;
    }

    public async Task<CustomerPortalResult> Handle(OpenCustomerPortalCommand command)
    {
        var subscription = await subscriptionRepository.FindByProfileIdOrFailAsync(command.ProfileId);

        if (subscription.StripeCustomerId is null)
            throw new StateConflictException("No Stripe customer associated with this subscription.", ErrorCodes.SubscriptionStateConflict);

        var result = await paymentProvider.OpenCustomerPortalAsync(
            new ExternalCustomerId(subscription.StripeCustomerId.Value),
            command.ReturnUrl);

        return new CustomerPortalResult(result.Url);
    }

}
