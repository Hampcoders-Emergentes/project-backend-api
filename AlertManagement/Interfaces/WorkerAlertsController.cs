using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using System.ComponentModel.DataAnnotations;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces;

public sealed record WorkerAnomalyReportResource([Required, StringLength(64)] string AreaId, [Required, StringLength(64)] string EquipmentId,
    [Required, StringLength(40)] string Category, [Required, StringLength(1000)] string Description);

/// <summary>
///     Mobile worker view of the store's alerts. The store comes from the worker token (never from the client); the
///     worker is recorded as reporter of manual reports.
/// </summary>
[ApiController, HumanAuthorize, WorkerAccess]
[Route("api/v1/workers/me")]
[Produces("application/json")]
public sealed class WorkerAlertsController(AlertService alerts, IStoreAccessFacade stores) : ControllerBase
{
    /// <summary>
    ///     Alert history of the worker's store, newest first, in the standard pagination envelope. Filters:
    ///     status=OPEN|ACKNOWLEDGED|ASSIGNED|RESOLVED, severity=CRITICAL|NON_CRITICAL, from/to (ISO timestamps with offset).
    /// </summary>
    [HttpGet("alerts")]
    public async Task<ActionResult<PagedResult<AlertResource>>> History([FromQuery] PageRequest paging, [FromQuery] string? status = null,
        [FromQuery] string? severity = null, [FromQuery] string? from = null, [FromQuery] string? to = null)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            return Ok(await alerts.ListStore(new StoreAlertScope(ctx.Owner, ctx.Worker.StoreId), status, severity, paging.Page, paging.PageSize,
                HttpContext.RequestAborted, from, to));
        }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }

    [HttpGet("alerts/active")]
    public async Task<ActionResult<ActiveAlertsResource>> Active()
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        return Ok(await alerts.ListActive(new StoreAlertScope(ctx.Owner, ctx.Worker.StoreId), HttpContext.RequestAborted));
    }

    /// <summary>
    ///     Confirms the worker has seen an active alert of their store (OPEN → ACKNOWLEDGED; already acknowledged or assigned
    ///     alerts are returned unchanged). The alert stays active until the manager resolves it. 404 for alerts of another
    ///     store; 409 ALERT_ALREADY_RESOLVED for resolved ones.
    /// </summary>
    [HttpPost("alerts/{alertId}/acknowledge")]
    public async Task<ActionResult<AlertResource>> Acknowledge(string alertId)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            return Ok(await alerts.AcknowledgeForWorker(ctx.Owner, ctx.Worker.StoreId, ctx.Worker.UserId, alertId, HttpContext.RequestAborted));
        }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.ResourceNotFound)); }
        catch (AlertAlreadyResolvedException e)
        {
            return Conflict(new { message = e.Message, errorCode = "ALERT_ALREADY_RESOLVED", alertId = e.AlertId, status = AlertStatus.Resolved,
                resolvedAtUtc = e.ResolvedAtUtc });
        }
    }

    [HttpPost("anomaly-reports")]
    public async Task<ActionResult<ManualReportResult>> Report(WorkerAnomalyReportResource body)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            var result = await alerts.Handle(new ReportEquipmentAnomalyCommand(ctx.Owner, ctx.Worker.StoreId, body.AreaId, body.EquipmentId,
                body.Category, body.Description, ctx.Worker.Dni, ctx.Worker.FullName), HttpContext.RequestAborted);
            return result.AttachedToExistingIncident ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
        }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.ResourceNotFound)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }

    private async Task<(WorkerIdentity Worker, Shared.Domain.Model.ValueObjects.UserId Owner)?> Owner()
    {
        if (HttpContext.CurrentWorker() is not { } worker) return null;
        var owner = await stores.OwnerOf(worker.StoreId, HttpContext.RequestAborted);
        return owner == null ? null : (worker, owner);
    }
}
