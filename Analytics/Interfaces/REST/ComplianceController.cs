using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.Idempotency;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Concurrency;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Application.Time;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.Analytics.Interfaces.REST;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChecklistItemInputResource([Required, StringLength(40)] string Code, [Required, StringLength(20)] string Result,
    [StringLength(500)] string? Notes);

/// <param name="ChecklistId">Draft to revise; omit to start a new checklist.</param>
/// <param name="InspectorId">Saved inspector (see compliance/inspectors) to record. Send it, or InspectorStaffId with InspectorName, not both.
/// With none of them a new checklist uses the store's default inspector and a draft keeps its current one.</param>
/// <param name="Status">DRAFT (default) saves progress; SUBMITTED finalizes the inspection when every item is answered (failed
/// items with notes), otherwise the checklist is kept as DRAFT and the response lists missingFields.</param>
/// <param name="WeekOf">Any date of the inspected week (defaults to today).</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveChecklistResource(
    [StringLength(42)] string? ChecklistId,
    [StringLength(60)] string? InspectorStaffId,
    [StringLength(120)] string? InspectorName,
    DateOnly? WeekOf,
    [Required, MaxLength(50)] IReadOnlyList<ChecklistItemInputResource> Items,
    [StringLength(2000)] string? Observations,
    [StringLength(20)] string Status = "DRAFT",
    [StringLength(42)] string? InspectorId = null);



/// <param name="From">Start of the period (ISO timestamp with offset); defaults to 90 days ago.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GenerateOhsReportResource(string? From, string? To);

/// <param name="DownloadUrl">Relative URL that streams the PDF; requires the same bearer token.</param>
public sealed record OhsReportResource(string ReportId, string StoreId, string FileName, string ContentType, long SizeBytes, DateTime FromUtc,
    DateTime ToUtc, DateTime GeneratedAtUtc, double ComplianceScore, bool IsSigned, string DownloadUrl);

/// <summary>
///     Regulatory compliance analytics of a store: weekly electrical checklists, compliance score and the
///     official, signed OHS dossier.
/// </summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}")]
[Produces("application/json")]
public sealed class ComplianceController(SafetyChecklistService records, ComplianceAssessmentService assessment) : ControllerBase
{
    public static readonly TimeSpan GenerationTimeout = TimeSpan.FromSeconds(30);

    private sealed class ReportGenerationTimeoutException() : Exception("The report could not be generated in time.");

    /// <summary>Inspection points of the weekly checklist and the accepted results.</summary>
    [HttpGet("compliance/checklists/template")]
    public ActionResult<ChecklistTemplateResource> Template(string storeId) => Ok(SafetyChecklistService.Template());

    /// <summary>
    ///     Saves a draft or submits the weekly inspection. An incomplete submission is not rejected: it is saved as DRAFT and
    ///     the response lists missingFields. Send checklistId to continue a draft. Always 200 with the saved checklist.
    /// </summary>
    [HttpPost("compliance/checklists")]
    [IdempotentEndpoint]
    public Task<ActionResult<WeeklySafetyChecklistResource>> SaveChecklist(string storeId, SaveChecklistResource body) =>
        Execute(actor =>
        {
            var status = (body.Status ?? "DRAFT").Trim().ToUpperInvariant();
            if (status is not ("DRAFT" or "SUBMITTED")) throw new ArgumentException("status must be DRAFT or SUBMITTED.");
            return records.Handle(new SaveWeeklyChecklistCommand(actor.Id, storeId, body.ChecklistId, body.InspectorId, body.InspectorStaffId, body.InspectorName,
                body.WeekOf, body.Items.Select(i => new ChecklistItemInput(i.Code, i.Result, i.Notes)).ToList(), body.Observations,
                status == "SUBMITTED"), HttpContext.RequestAborted);
        });

    /// <summary>Past inspections, newest week first. Filters: status=DRAFT|SUBMITTED, fromWeek/toWeek (yyyy-MM-dd).</summary>
    [HttpGet("compliance/checklists")]
    public Task<ActionResult<PagedResult<WeeklySafetyChecklistResource>>> ListChecklists(string storeId, [FromQuery] string? status = null,
        [FromQuery] DateOnly? fromWeek = null, [FromQuery] DateOnly? toWeek = null, [FromQuery] PageRequest? paging = null) =>
        Execute(actor => records.Handle(new ListWeeklyChecklistsQuery(actor.Id, storeId, status, fromWeek, toWeek, (paging ??= new()).Page, paging.PageSize),
            HttpContext.RequestAborted));

    /// <summary>Facility health score (0-100) with its weighted components.</summary>
    [HttpGet("compliance/score")]
    public Task<ActionResult<ComplianceScoreResource>> Score(string storeId) =>
        Execute(actor => assessment.Handle(new GetComplianceScoreQuery(actor.Id, storeId), HttpContext.RequestAborted));

    /// <summary>Generates the official OHS dossier (PDF) for a period of up to 366 days (default: last 90 days).</summary>
    [HttpPost("compliance/reports/generate")]
    [ProducesResponseType(typeof(OhsReportResource), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OhsReportResource>> Generate(string storeId, GenerateOhsReportResource? body,
        [FromServices] Hampcoders.Electrolink.API.Shared.Infrastructure.Concurrency.ReportGenerationGuard guard)
    {
        if (HttpContext.Items["User"] is not User caller) return Unauthorized();
        using var lease = guard.TryBegin("ohs-report", caller.Id.Value, storeId);
        if (lease == null)
            return Conflict(ErrorBodies.Coded("A report for this store is already being generated. Retry when it finishes.",
                Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions.ErrorCodes.ReportInProgress));
        return await Execute(async actor =>
        {
            var now = DateTime.UtcNow;
            var interval = body?.From == null && body?.To == null
                ? new ExplicitUtcInterval(now.AddDays(-90), now)
                : ExplicitUtcInterval.Parse(body.From, body.To, 366);
            // Generation is bounded; a timeout answers 503 (retryable) instead of holding the request.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
            timeout.CancelAfter(GenerationTimeout);
            try
            {
                return Resource(storeId, await assessment.Handle(new GenerateOhsReportCommand(actor.Id, storeId, interval.FromUtc, interval.ToUtc),
                    timeout.Token));
            }
            catch (OperationCanceledException) when (!HttpContext.RequestAborted.IsCancellationRequested)
            {
                throw new ReportGenerationTimeoutException();
            }
        }, value => Created(value.DownloadUrl, value));
    }

    /// <summary>Dossiers generated for the store, newest first.</summary>
    [HttpGet("compliance/reports")]
    public Task<ActionResult<PagedResult<OhsReportResource>>> ListReports(string storeId, [FromQuery] PageRequest paging) =>
        Execute(async actor => PagedResponse.From((await assessment.Handle(new ListOhsReportsQuery(actor.Id, storeId), HttpContext.RequestAborted))
            .Select(r => Resource(storeId, r)), paging));

    /// <summary>Streams a generated dossier with Content-Disposition: attachment.</summary>
    [HttpGet("compliance/reports/{reportId}/download")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Download(string storeId, string reportId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            var report = await assessment.Handle(new GetOhsReportFileQuery(actor.Id, storeId, reportId), HttpContext.RequestAborted);
            Response.Headers.CacheControl = "private, no-store";
            return File(report.Content, report.ContentType, report.FileName);
        }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
    }

    private static OhsReportResource Resource(string storeId, OhsReportMetadata m) => new(m.ReportId, m.StoreId, m.FileName, m.ContentType,
        m.SizeBytes, m.FromUtc, m.ToUtc, m.GeneratedAtUtc, m.ComplianceScore, m.IsSigned,
        $"/api/v1/stores/{storeId}/compliance/reports/{m.ReportId}/download");

    private async Task<ActionResult<T>> Execute<T>(Func<User, Task<T>> action, Func<T, ActionResult<T>>? created = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { var value = await action(actor); return created != null ? created(value) : Ok(value); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (ComplianceConflictException e) { return Conflict(e.ErrorCode == null ? new { message = e.Message } : ErrorBodies.Coded(e.Message, e.ErrorCode)); }
        catch (ReportGenerationTimeoutException e)
        {
            Response.Headers.RetryAfter = "30";
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = e.Message + " Retry the request.", errorCode = "REPORT_GENERATION_TIMEOUT", retryable = true });
        }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
