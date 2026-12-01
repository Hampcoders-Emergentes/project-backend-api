using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;
namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces;

/// <param name="WorkerId">Worker account id of the store (GET /stores/{storeId}/workers).</param>
/// <param name="ShiftId">Shift of the store's roster (GET /stores/{storeId}/shifts/assignments).</param>
/// <param name="WorkerCode">Free employee code, with <paramref name="WorkerName"/>, for roster workers without an account.</param>
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record AssignOnDutyWorkerResource(
    [System.ComponentModel.DataAnnotations.StringLength(64)] string? WorkerId,
    [System.ComponentModel.DataAnnotations.StringLength(60)] string? ShiftId,
    [System.ComponentModel.DataAnnotations.StringLength(60)] string? WorkerCode,
    [System.ComponentModel.DataAnnotations.StringLength(120)] string? WorkerName);

[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/alerts")]
[Produces("application/json")]
public sealed class StoreAlertsController(AlertService alerts) : ControllerBase
{
    /// <summary>Paged alert history. Filters: status=OPEN|ACKNOWLEDGED, severity=CRITICAL|NON_CRITICAL, equipmentId, from/to.</summary>
    [HttpGet]
    public Task<ActionResult<PagedResult<AlertResource>>> List(string storeId,
        [FromQuery] string? equipmentId = null, [FromQuery] string? status = null, [FromQuery] string? severity = null,
        [FromQuery] PageRequest? paging = null, [FromQuery] string? from = null, [FromQuery] string? to = null) =>
        Execute(scope => alerts.ListStore(scope, status, severity, (paging ??= new()).Page, paging.PageSize, HttpContext.RequestAborted, from, to), storeId, equipmentId);

    /// <summary>
    ///     Active alerts (OPEN, ACKNOWLEDGED, ASSIGNED), critical first, newest first, at most <paramref name="limit"/> (1–100,
    ///     default 100) per page. Without a cursor the response is the first page and fixes a snapshot (latestSequence); while
    ///     hasMore is true, pass nextCursor to get the next page of the same snapshot. Then follow changes with
    ///     GET .../alerts/changes?afterSequence=latestSequence. openCritical, openNonCritical and hasCriticalLeakage are live totals
    ///     of the whole scope and may exceed the items returned. 400 for an invalid limit or cursor, or a cursor issued for another
    ///     store or equipment filter.
    /// </summary>
    [HttpGet("active")]
    public Task<ActionResult<ActiveAlertsResource>> Active(string storeId, [FromQuery] string? equipmentId = null,
        [FromQuery] int limit = AlertService.DefaultActivePageSize, [FromQuery] string? cursor = null) =>
        Execute(scope => alerts.ListActive(scope, HttpContext.RequestAborted, limit, cursor), storeId, equipmentId);

    /// <summary>
    ///     Delta for reconnecting realtime clients: alerts created or changed after <paramref name="afterSequence"/> (current
    ///     state, ordered by sequence) and the cursor for the next call. Start from the latestSequence of GET .../alerts/active
    ///     or from the highest sequence received over the hub.
    /// </summary>
    [HttpGet("changes")]
    [ProducesResponseType(typeof(AlertChangesResponse), StatusCodes.Status200OK)]
    public Task<ActionResult<AlertChangesResponse>> Changes(string storeId, [FromQuery] long afterSequence = 0,
        [FromQuery] int limit = 100, [FromQuery] string? equipmentId = null) =>
        Execute(scope => alerts.Changes(scope, afterSequence, limit, HttpContext.RequestAborted), storeId, equipmentId);

    /// <summary>
    ///     Completes (or corrects) who was on duty when the alert happened, when the roster gave no automatic attribution.
    ///     Send exactly one of workerId, shiftId or workerCode + workerName. Pushed as ReceiveAlertUpdated.
    /// </summary>
    [HttpPut("{alertId}/on-duty-worker")]
    public async Task<ActionResult<AlertResource>> AssignOnDutyWorker(string storeId, string alertId, AssignOnDutyWorkerResource body)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            var result = await alerts.Handle(new AssignOnDutyWorkerCommand(actor.Id, storeId, alertId, body.WorkerId, body.ShiftId,
                body.WorkerCode, body.WorkerName), HttpContext.RequestAborted);
            return Ok(result.Alert);
        }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }

    /// <summary>Per-channel delivery status of the alert: in-app feed, email/SMS/webhook routes (with fallbacks) and n8n events.</summary>
    [HttpGet("{alertId}/deliveries")]
    public async Task<ActionResult<AlertDeliveriesResource>> Deliveries(string storeId, string alertId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { return Ok(await alerts.Deliveries(actor.Id, storeId, alertId, HttpContext.RequestAborted)); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
    }

    private async Task<ActionResult<T>> Execute<T>(Func<StoreAlertScope, Task<T>> action, string storeId, string? equipmentId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        // MVC maps empty strings to null. Preserve presence so an empty equipment filter is rejected.
        var equipment = Request.Query.ContainsKey("equipmentId") ? equipmentId ?? "" : null;
        try { return Ok(await action(new StoreAlertScope(actor.Id, storeId, equipment))); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}
