using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Microsoft.AspNetCore.Mvc;
namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DispatchAlertResource([Required, StringLength(70)] string AlertId);

/// <summary>
///     Internal dispatch trigger for trusted services (X-Internal-Key, see InternalApi:Key). Re-sends a stored alert to in-app clients and
///     queues the external routes the store requires that were not queued yet; safe to call repeatedly.
/// </summary>
[ApiController]
[Route("api/v1/alerts/dispatch")]
[Produces("application/json")]
[RequireInternalApiKey]
public sealed class AlertDispatchController(AlertService alerts) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(AlertDispatchResultResource), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Dispatch(DispatchAlertResource body)
    {
        try { return Accepted(await alerts.Dispatch(body.AlertId, HttpContext.RequestAborted)); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Alert not found.", notFound.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
