using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
﻿using Hampcoders.Electrolink.API.IAM.Infrastructure.Tokens.Claims;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Queries;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Services;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST.Transform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST;

[ApiController]
[Route("api/v1/subscriptions")]
// M3.31 (user decision): the ProfileId comes from the IAM user through Profiles, never from the JWT claim. Active and
// Suspended profiles (a failed payment suspends the profile) may use these endpoints; any other actor → 403.
public class SubscriptionsController(
    ISubscriptionCommandService commandService,
    ISubscriptionQueryService   queryService,
    ISubscriptionProfileResolver profiles) : ControllerBase
{
    private async Task<(string? ProfileId, ActionResult? Denied)> ResolveProfileAsync()
    {
        if (HttpContext.Items["User"] is not User actor) return (null, Unauthorized());
        if (actor.Status != EUserStatus.Active) return (null, StatusCode(StatusCodes.Status403Forbidden));
        var profileId = await profiles.ResolveSubscriptionProfileIdAsync(actor.Id.Value);
        return profileId is null ? (null, StatusCode(StatusCodes.Status403Forbidden)) : (profileId, null);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> GetMySubscription()
    {
        var (profileId, denied) = await ResolveProfileAsync();
        if (denied is not null) return denied;
        Domain.Model.Aggregates.Subscription subscription;
        try
        {
            subscription = await queryService.Handle(new GetMySubscriptionQuery(profileId!));
        }
        catch (Domain.Model.Exceptions.SubscriptionNotFoundException)
        {
            // The BASIC subscription is created right after profile completion; if that failed (e.g. the payment provider
            // was down), it is created now, so the client always has a retry path. A provider failure answers 502.
            var actor = (User)HttpContext.Items["User"]!;
            subscription = await commandService.Handle(new CreateSubscriptionCommand(actor.Id, ProfileId.From(profileId!)));
        }
        return Ok(MySubscriptionResourceFromEntityAssembler.ToResource(subscription));
    }

    [HttpGet("me/payment-history")]
    [Authorize]
    public async Task<IActionResult> GetPaymentHistory([FromQuery] PageRequest paging)
    {
        var (profileId, denied) = await ResolveProfileAsync();
        if (denied is not null) return denied;
        var records = await queryService.Handle(new GetPaymentHistoryQuery(profileId!, paging.Page, paging.PageSize));
        var total = await queryService.CountPaymentHistory(profileId!);
        return Ok(PagedResponse.Create(PaymentHistoryResourceFromEntityAssembler.ToResources(records), paging, total));
    }

    [HttpGet("me/status-alert")]
    [Authorize]
    public async Task<IActionResult> GetStatusAlert()
    {
        var (profileId, denied) = await ResolveProfileAsync();
        if (denied is not null) return denied;
        var subscription = await queryService.Handle(new GetSubscriptionStatusAlertQuery(profileId!));

        if (subscription is null) return NoContent();

        return Ok(SubscriptionStatusAlertResourceFromEntityAssembler.ToResource(subscription, null));
    }

    [HttpPost("checkout")]
    [Authorize]
    public async Task<IActionResult> InitiateCheckout([FromBody] InitiateCheckoutResource resource)
    {
        var (profileId, denied) = await ResolveProfileAsync();
        if (denied is not null) return denied;
        var command   = InitiateCheckoutCommandFromResourceAssembler.ToCommand(profileId!, resource);
        var result = await commandService.Handle(command);
        return Ok(new CheckoutUrlResource(result.CheckoutUrl, result.SessionId));
    }

    [HttpPost("me/cancel")]
    [Authorize]
    [RefreshesAccessToken]
    public async Task<IActionResult> CancelSubscription([FromBody] CancelSubscriptionResource resource)
    {
        var (profileId, denied) = await ResolveProfileAsync();
        if (denied is not null) return denied;
        var command   = CancelSubscriptionCommandFromResourceAssembler.ToCommand(profileId!, resource);
        var subscription = await commandService.Handle(command);
        return Ok(MySubscriptionResourceFromEntityAssembler.ToResource(subscription));
    }

    [HttpPost("me/portal")]
    [Authorize]
    public async Task<IActionResult> OpenCustomerPortal([FromBody] OpenCustomerPortalResource resource)
    {
        var (profileId, denied) = await ResolveProfileAsync();
        if (denied is not null) return denied;
        var command = new OpenCustomerPortalCommand(profileId!, resource.ReturnUrl);
        var result = await commandService.Handle(command);
        return Ok(new CustomerPortalUrlResource(result.PortalUrl));
    }
}
