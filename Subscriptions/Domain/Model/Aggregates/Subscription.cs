using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Events;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Aggregates;

/// <summary>
/// Aggregate Root: Subscription
/// 
/// Manages the lifecycle of a store manager's SaaS subscription:
/// - BASIC tier (no billing)
/// - PREMIUM tier (monthly or annual billing through Stripe)
/// 
/// States: ACTIVE, GRACE_PERIOD, CANCELLED_PENDING, DEGRADED
/// </summary>
public class Subscription : BaseAggregateRoot
{
    public SubscriptionId SubscriptionId { get; private set; }
    public UserId UserId { get; private set; }
    public ProfileId ProfileId { get; private set; }

    public PlanType PlanType { get; private set; }
    public BillingCycle? BillingCycle { get; private set; }

    public SubscriptionStatus Status { get; private set; }
    public bool CancelAtPeriodEnd { get; private set; }

    public StripeCustomerId StripeCustomerId { get; private set; }
    public StripeSubscriptionId? StripeSubscriptionId { get; private set; }

    public BillingPeriod? BillingPeriod { get; private set; }

    public DateTime? GracePeriodEndsAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    private readonly List<PaymentRecord> _paymentRecords = [];
    public IReadOnlyCollection<PaymentRecord> PaymentRecords => _paymentRecords.AsReadOnly();

    private Subscription() { }

    internal void AddPaymentRecord(PaymentRecord record)
    {
        _paymentRecords.Add(record);
    }

    public bool HasPaymentWithInvoice(string stripeInvoiceId)
        => _paymentRecords.Any(p => p.StripeInvoiceId.Value == stripeInvoiceId);

    public PaymentRecord? FindLastSuccessfulPayment()
        => _paymentRecords
            .Where(p => p.Status == PaymentStatus.Succeeded)
            .OrderByDescending(p => p.ProcessedAt)
            .FirstOrDefault();

    // ── Factory Method: Initialize ────────────────────────
    /// <summary>
    /// Factory method to initialize a new subscription for a user.
    /// Called by InitializeSubscriptionForNewUser policy after ProfileCompleted event.
    /// 
    /// State: BASIC, no Stripe subscription yet.
    /// </summary>
    public static Subscription Initialize(
        UserId userId,
        ProfileId profileId,
        StripeCustomerId stripeCustomerId)
    {
        var subscription = new Subscription
        {
            SubscriptionId = SubscriptionId.NewSubscriptionId(),
            UserId = userId,
            ProfileId = profileId,
            PlanType = PlanType.Basic,
            BillingCycle = null,
            Status = SubscriptionStatus.Active,
            CancelAtPeriodEnd = false,
            StripeCustomerId = stripeCustomerId,
            StripeSubscriptionId = null,
            BillingPeriod = null,
            GracePeriodEndsAt = null,
        };

        subscription.RaiseDomainEvent(new SubscriptionInitializedEvent(
            subscription.SubscriptionId.Value,
            subscription.UserId.Value,
            subscription.ProfileId.Value,
            subscription.PlanType.ToString(),
            subscription.StripeCustomerId.Value,
            DateTime.UtcNow));

        return subscription;
    }

    // ── Method: InitiateCheckout ──────────────────────────
    /// <summary>
    /// User initiates checkout for PREMIUM upgrade from BASIC.
    /// Validates state and emits CheckoutInitiatedEvent.
    /// Returns the session ID for Stripe redirection.
    /// </summary>
    public StripeCheckoutSessionId InitiateCheckout(
        BillingCycle billingCycle,
        StripeCheckoutSessionId sessionId)
    {
        if (!PlanType.IsBasic)
            throw new InvalidOperationException("User is already on a Premium plan.");
        
        if (Status.IsInGracePeriod)
            throw new InvalidOperationException("Cannot initiate checkout while in grace period.");

        RaiseDomainEvent(new CheckoutInitiatedEvent(
            SubscriptionId.Value,
            UserId.Value,
            billingCycle.ToString(),
            sessionId.Value,
            DateTime.UtcNow));

        return sessionId;
    }

    // ── Method: Activate ─────────────────────────────────
    /// <summary>
    /// Webhook: invoice.payment_succeeded (billing_reason: subscription_create)
    /// Transitions from BASIC to PREMIUM after successful payment.
    /// Idempotent: ignores if already activated with same stripeSubscriptionId.
    /// </summary>
    public void Activate(
        StripeSubscriptionId stripeSubscriptionId,
        BillingCycle billingCycle,
        BillingPeriod billingPeriod)
    {
        // Idempotency check
        if (PlanType.IsPremium && StripeSubscriptionId == stripeSubscriptionId)
            return;

        if (!PlanType.IsBasic)
            throw new InvalidOperationException("Subscription is not in BASIC plan to activate.");

        PlanType = PlanType.Premium;
        BillingCycle = billingCycle;
        StripeSubscriptionId = stripeSubscriptionId;
        BillingPeriod = billingPeriod;
        Status = SubscriptionStatus.Active;

        RaiseDomainEvent(new SubscriptionActivatedEvent(
            SubscriptionId.Value,
            UserId.Value,
            PlanType.ToString(),
            billingCycle.ToString(),
            stripeSubscriptionId.Value,
            billingPeriod.PeriodStart,
            billingPeriod.PeriodEnd,
            DateTime.UtcNow));
    }

    // ── Method: RecordRenewal ────────────────────────────
    /// <summary>
    /// Webhook: invoice.payment_succeeded (billing_reason: subscription_cycle)
    /// Records successful renewal and recovers from grace period if applicable.
    /// </summary>
    public void RecordRenewal(BillingPeriod newPeriod, StripeInvoiceId invoiceId)
    {
        bool wasInGracePeriod = Status.IsInGracePeriod;

        BillingPeriod = newPeriod;
        Status = SubscriptionStatus.Active;
        GracePeriodEndsAt = null;

        RaiseDomainEvent(new PaymentProcessedEvent(
            SubscriptionId.Value,
            UserId.Value,
            invoiceId.Value,
            newPeriod.PeriodEnd,
            wasInGracePeriod,
            DateTime.UtcNow));
    }

    // ── Method: StartGracePeriod ────────────────────────
    /// <summary>
    /// Webhook: invoice.payment_failed
    /// Initiates 7-day grace period for PREMIUM subscriptions.
    /// Validates state: only PREMIUM ACTIVE subscriptions can enter grace period.
    /// </summary>
    public void StartGracePeriod(StripeInvoiceId invoiceId, DateTime failedAt)
    {
        if (!PlanType.IsPremium || !Status.IsActive)
            throw new InvalidOperationException(
                "Grace period only applies to active Premium subscriptions.");

        // Idempotency: if already in grace period, ignore retry
        if (Status.IsInGracePeriod) return;

        var gracePeriodEndsAt = failedAt.AddDays(7);
        Status = SubscriptionStatus.GracePeriod;
        GracePeriodEndsAt = gracePeriodEndsAt;

        RaiseDomainEvent(new GracePeriodStartedEvent(
            SubscriptionId.Value,
            UserId.Value,
            PlanType.ToString(),
            invoiceId.Value,
            gracePeriodEndsAt,
            failedAt));

        RaiseDomainEvent(new PaymentFailedEvent(
            SubscriptionId.Value,
            UserId.Value,
            ProfileId.Value,
            invoiceId.Value,
            failedAt));
    }

    // ── Method: Degrade ──────────────────────────────────
    /// <summary>
    /// Webhook: customer.subscription.deleted  /  Scheduled Job (grace period expiration)
    /// Downgrade from PREMIUM to BASIC.
    /// Valid transitions: GRACE_PERIOD → ACTIVE (BASIC) or CANCELLED_PENDING → ACTIVE (BASIC)
    /// </summary>
    public void Degrade(DegradationReason reason, DateTime degradedAt)
    {
        if (!Status.IsInGracePeriod && !Status.IsCancelledPending)
            throw new InvalidOperationException(
                "Subscription cannot be degraded from its current status.");

        PlanType = PlanType.Basic;
        Status = SubscriptionStatus.Active;
        StripeSubscriptionId = null;
        BillingCycle = null;
        BillingPeriod = null;
        GracePeriodEndsAt = null;
        CancelAtPeriodEnd = false;

        UpdatedAt = DateTime.UtcNow;

        RaiseDomainEvent(new SubscriptionDegradedEvent(
            SubscriptionId.Value,
            UserId.Value,
            "PREMIUM",
            PlanType.ToString(),
            reason.ToString(),
            degradedAt));
    }

    // ── Method: ScheduleCancellation ─────────────────────
    /// <summary>
    /// User voluntarily cancels PREMIUM subscription.
    /// Marks cancel_at_period_end = true in Stripe.
    /// Subscription remains ACTIVE until period end, then degrades to BASIC.
    /// </summary>
    public void ScheduleCancellation(string cancellationReason, DateTime scheduledAt)
    {
        if (!PlanType.IsPremium)
            throw new InvalidOperationException("Only Premium subscriptions can be cancelled.");
        
        if (CancelAtPeriodEnd)
            throw new InvalidOperationException("Cancellation already scheduled.");

        CancelAtPeriodEnd = true;
        Status = SubscriptionStatus.CancelledPending;

        RaiseDomainEvent(new SubscriptionCancellationScheduledEvent(
            SubscriptionId.Value,
            UserId.Value,
            PlanType.ToString(),
            BillingPeriod?.PeriodEnd ?? throw new InvalidOperationException("BillingPeriod is required for a Premium subscription."),
            cancellationReason,
            scheduledAt));
    }

    // ── Method: UpdateBillingCycle ──────────────────────
    /// <summary>
    /// Webhook: customer.subscription.updated
    /// User changes billing cycle (Monthly ↔ Annual) from Stripe Customer Portal.
    /// </summary>
    public void UpdateBillingCycle(BillingCycle newCycle, BillingPeriod newPeriod)
    {
        var previousCycle = BillingCycle!;
        BillingCycle = newCycle;
        BillingPeriod = newPeriod;

        RaiseDomainEvent(new SubscriptionBillingCycleChangedEvent(
            SubscriptionId.Value,
            UserId.Value,
            previousCycle.ToString(),
            newCycle.ToString(),
            newPeriod.PeriodEnd,
            DateTime.UtcNow));
    }
}
