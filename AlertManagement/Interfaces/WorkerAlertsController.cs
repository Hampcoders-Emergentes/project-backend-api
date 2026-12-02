using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using System.ComponentModel.DataAnnotations;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.Idempotency;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces;

public sealed record WorkerAnomalyReportResource([Required, StringLength(64)] string AreaId, [Required, StringLength(64)] string EquipmentId,
    [Required, StringLength(40)] string Category, [Required, StringLength(1000)] string Description);

/// <param name="ProviderId">The <c>publicId</c> returned by the upload-url call, once the file has been uploaded to it.</param>
public sealed record RegisterReportPhotoResource([Required, StringLength(255)] string ProviderId);

/// <summary>
///     Mobile worker view of the store's alerts. The store comes from the worker token (never from the client); the
///     worker is recorded as reporter of manual reports.
/// </summary>
[ApiController, HumanAuthorize, WorkerAccess]
[Route("api/v1/workers/me")]
[Produces("application/json")]
public sealed class WorkerAlertsController(AlertService alerts, ReportPhotoService photos, IStoreAccessFacade stores) : ControllerBase
{
    /// <summary>
    ///     Alert history of the worker's store, newest first, in the standard pagination envelope. Filters:
    ///     status=OPEN|ACKNOWLEDGED|ASSIGNED|RESOLVED, severity=CRITICAL|NON_CRITICAL, from/to (ISO timestamps with offset),
    ///     archived=false (default: hide the alerts this worker archived) | true (only archived) | all.
    /// </summary>
    [HttpGet("alerts")]
    public async Task<ActionResult<PagedResult<AlertResource>>> History([FromQuery] PageRequest paging, [FromQuery] string? status = null,
        [FromQuery] string? severity = null, [FromQuery] string? from = null, [FromQuery] string? to = null, [FromQuery] string? archived = null)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        var mode = (archived?.Trim().ToLowerInvariant()) switch
        {
            null or "" or "false" => ArchiveMode.Exclude, "true" => ArchiveMode.Only, "all" => ArchiveMode.All, _ => (ArchiveMode?)null
        };
        if (mode is null) return BadRequest(ErrorBodies.Coded("archived must be false, true or all.", ErrorCodes.ValidationFailed));
        try
        {
            return Ok(await alerts.ListStore(new StoreAlertScope(ctx.Owner, ctx.Worker.StoreId), status, severity, paging.Page, paging.PageSize,
                HttpContext.RequestAborted, from, to, new AlertArchiveView(ctx.Worker.UserId.Value, mode.Value)));
        }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }

    /// <summary>
    ///     Active alerts of the worker's store, paginated like the manager's GET .../alerts/active: at most
    ///     <paramref name="limit"/> (1–100, default 100) per page, nextCursor while hasMore, live counters and leakage flag.
    /// </summary>
    [HttpGet("alerts/active")]
    public async Task<ActionResult<ActiveAlertsResource>> Active([FromQuery] int limit = AlertService.DefaultActivePageSize,
        [FromQuery] string? cursor = null)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            return Ok(await alerts.ListActive(new StoreAlertScope(ctx.Owner, ctx.Worker.StoreId), HttpContext.RequestAborted, limit, cursor));
        }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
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

    /// <summary>
    ///     Hides a resolved alert from this worker's history (GET alerts, default archived=false). Per worker: the alert, the manager's
    ///     view and other workers are unaffected. Idempotent, 200 with the alert. 404 for alerts of another store; 409
    ///     ALERT_NOT_RESOLVED while the alert is still active.
    /// </summary>
    [HttpPost("alerts/{alertId}/archive")]
    public async Task<ActionResult<AlertResource>> Archive(string alertId)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try { return Ok(await alerts.SetArchivedForWorker(ctx.Worker.UserId, ctx.Worker.StoreId, alertId, true, HttpContext.RequestAborted)); }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.ResourceNotFound)); }
        catch (AlertNotResolvedException e)
        {
            return Conflict(new { message = e.Message, errorCode = "ALERT_NOT_RESOLVED", alertId = e.AlertId, status = e.Status });
        }
    }

    /// <summary>Restores an archived alert to this worker's history. Idempotent, 200 with the alert.</summary>
    [HttpDelete("alerts/{alertId}/archive")]
    public async Task<ActionResult<AlertResource>> Unarchive(string alertId)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try { return Ok(await alerts.SetArchivedForWorker(ctx.Worker.UserId, ctx.Worker.StoreId, alertId, false, HttpContext.RequestAborted)); }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.ResourceNotFound)); }
    }

    /// <summary>
    ///     Reports an anomaly seen or heard on the equipment. 201 when it opens a manual incident, 200 when it is attached to the
    ///     equipment's open incident; either way <c>reportId</c> identifies this report (photos are registered against it).
    ///     With an Idempotency-Key header (recommended: the phone may retry from an offline queue), a retry with the same key
    ///     returns 200 with the same <c>reportId</c>, the incident's current state and Idempotent-Replayed: true, also after a server
    ///     restart, without recording or notifying anything again. The same key with a different area, equipment, category or
    ///     description returns 422 IDEMPOTENCY_KEY_REUSED.
    /// </summary>
    [HttpPost("anomaly-reports")]
    public async Task<ActionResult<ManualReportResult>> Report(WorkerAnomalyReportResource body,
        [FromHeader(Name = IdempotencyHeaders.Key)] string? idempotencyKey = null)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            var result = await alerts.Handle(new ReportEquipmentAnomalyCommand(ctx.Owner, ctx.Worker.StoreId, body.AreaId, body.EquipmentId,
                body.Category, body.Description, ctx.Worker.Dni, ctx.Worker.FullName, ctx.Worker.UserId.Value, idempotencyKey),
                HttpContext.RequestAborted);
            if (result.Replayed)
            {
                Response.Headers[IdempotencyHeaders.Replayed] = "true";
                return Ok(result);
            }
            return result.AttachedToExistingIncident ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
        }
        catch (AnomalyReportKeyReusedException e) { return UnprocessableEntity(ErrorBodies.Coded(e.Message, e.ErrorCode)); }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.ResourceNotFound)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }

    /// <summary>
    ///     Signature for uploading one photo of a report the worker submitted, straight to the storage provider. Ask once per
    ///     photo. 404 for reports of another store or another worker; 409 PHOTO_LIMIT_REACHED when the report already has 3 photos;
    ///     409 PHOTO_WINDOW_CLOSED when the incident was resolved too long ago; 429 when too many signatures were requested for
    ///     the report; 503 when photo storage is not configured.
    /// </summary>
    [HttpPost("anomaly-reports/{reportId}/photos/upload-url")]
    public async Task<ActionResult<ReportPhotoUploadResource>> PhotoUploadUrl(string reportId)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            return Ok(await photos.RequestUpload(Actor(ctx), reportId, HttpContext.RequestAborted));
        }
        catch (Exception e) when (PhotoError(e) is { } error) { return error; }
    }

    /// <summary>
    ///     Registers a photo uploaded with a signature from upload-url. The server asks the provider for the file and takes its
    ///     format, size and dimensions from there. 201 with the photo; 200 when the same providerId was already registered.
    ///     Registering pushes ReceiveAlertUpdated and moves the alert to a new change sequence. 400 when the providerId was not
    ///     issued for this report, no file was uploaded under it or the file is not a JPEG, PNG or WebP image; 413 when it is
    ///     larger than 5 MB; 502 when the provider fails.
    /// </summary>
    [HttpPost("anomaly-reports/{reportId}/photos")]
    public async Task<ActionResult<ReportPhotoResource>> RegisterPhoto(string reportId, RegisterReportPhotoResource body)
    {
        if (await Owner() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            var result = await photos.Register(Actor(ctx), reportId, body.ProviderId, HttpContext.RequestAborted);
            return result.Created ? StatusCode(StatusCodes.Status201Created, result.Photo) : Ok(result.Photo);
        }
        catch (Exception e) when (PhotoError(e) is { } error) { return error; }
    }

    private ActionResult? PhotoError(Exception e)
    {
        switch (e)
        {
            case HierarchyNotFoundException:
                return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.ResourceNotFound));
            case ReportPhotoLimitReachedException or ReportPhotoWindowClosedException:
                return Conflict(ErrorBodies.Coded(e.Message, ((ICodedError)e).ErrorCode));
            case ReportPhotoTooLargeException tooLarge:
                return StatusCode(StatusCodes.Status413PayloadTooLarge, ErrorBodies.Coded(e.Message, tooLarge.ErrorCode));
            case ReportPhotoSignaturesThrottledException throttled:
                Response.Headers.RetryAfter = throttled.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return StatusCode(StatusCodes.Status429TooManyRequests, ErrorBodies.Coded(e.Message, throttled.ErrorCode));
            case ReportPhotoStorageUnavailableException unavailable:
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ErrorBodies.Coded(e.Message, unavailable.ErrorCode));
            case ReportPhotoStorageException:
                return StatusCode(StatusCodes.Status502BadGateway, ErrorBodies.Coded(e.Message, ErrorCodes.UpstreamFailure));
            case ArgumentException:
                return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed));
            default:
                return null;
        }
    }

    private static WorkerReportActor Actor((WorkerIdentity Worker, Shared.Domain.Model.ValueObjects.UserId Owner) ctx) =>
        new(ctx.Owner, ctx.Worker.StoreId, ctx.Worker.UserId.Value);

    private async Task<(WorkerIdentity Worker, Shared.Domain.Model.ValueObjects.UserId Owner)?> Owner()
    {
        if (HttpContext.CurrentWorker() is not { } worker) return null;
        var owner = await stores.OwnerOf(worker.StoreId, HttpContext.RequestAborted);
        return owner == null ? null : (worker, owner);
    }
}
