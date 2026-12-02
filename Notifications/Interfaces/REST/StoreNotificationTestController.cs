using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.Notifications.Application;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;
namespace Hampcoders.Electrolink.API.Notifications.Interfaces.REST;

/// <param name="Channel">EMAIL or SMS.</param>
/// <param name="RecipientEmail">EMAIL only; defaults to the caller's email.</param>
/// <param name="RecipientPhone">SMS only, E.164; defaults to the phone of the caller's profile.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TestNotificationRouteResource([Required, StringLength(30)] string Channel,
    [StringLength(254)] string? RecipientEmail = null, [StringLength(20)] string? RecipientPhone = null);

/// <summary>Sends a clearly labelled test message so a manager can verify delivery (through n8n or a direct provider).</summary>
[ApiController, HumanAuthorize, RequireAccessRole(AccessRole.Manager, AccessRole.Admin, AccessRole.SuperAdmin)]
[Route("api/v1/stores/{storeId}/notification-routes/test")]
[Produces("application/json")]
public sealed class StoreNotificationTestController(StoreNotificationTestService service) : ControllerBase
{
    /// <response code="202">QUEUED: handed to n8n, which delivers it. SENT-style direct delivery also answers 202 with status SENT.</response>
    /// <response code="409">The channel only writes to the server log in this deployment.</response>
    [HttpPost]
    [ProducesResponseType(typeof(TestNotificationResult), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Post(string storeId, TestNotificationRouteResource body)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            var result = await service.Handle(new SendTestNotificationCommand(actor.Id, actor.Email.Value, storeId, body.Channel,
                body.RecipientEmail, body.RecipientPhone), HttpContext.RequestAborted);
            return Accepted(result);
        }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (NotificationChannelUnavailableException e) { return Conflict(ErrorBodies.Coded(e.Message, "NOTIFICATION_CHANNEL_UNAVAILABLE")); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException or Interfaces.ACL.EmailDeliveryException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, ErrorBodies.Coded("The test message could not be handed to the provider.", "NOTIFICATION_PROVIDER_FAILED"));
        }
    }
}
