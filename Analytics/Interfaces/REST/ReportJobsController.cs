using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Application.Time;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.Analytics.Interfaces.REST;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QueueEnergyReportResource([Required] string From, [Required] string To, [Required, StringLength(10)] string Format);

/// <param name="From">Start of the period (ISO timestamp with offset); defaults to 90 days ago.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QueueOhsReportResource(string? From, string? To);

/// <summary>
///     Asynchronous report generation: the request is queued (202 with a jobId), a background worker generates the file,
///     and the client polls the job until COMPLETED, then downloads from downloadUrl (the same download endpoints as the
///     synchronous reports). A report service that fails or times out leaves the job QUEUED for an automatic retry (up to 3
///     attempts) before it is FAILED. Repeating an identical request while it is still QUEUED or PROCESSING returns that job (200).
/// </summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}")]
[Produces("application/json")]
public sealed class ReportJobsController(ReportJobService jobs) : ControllerBase
{
    /// <summary>Queues an energy efficiency report (csv or pdf) for [from, to) (max 31 days).</summary>
    [HttpPost("analytics/report-jobs")]
    [ProducesResponseType(typeof(ReportJobResource), StatusCodes.Status202Accepted)]
    public Task<ActionResult<ReportJobResource>> QueueEnergy(string storeId, QueueEnergyReportResource body) => Queue(actor =>
    {
        var interval = ExplicitUtcInterval.Parse(body.From, body.To);
        return jobs.Handle(new QueueEnergyReportCommand(actor.Id, storeId, interval.FromUtc, interval.ToUtc, body.Format), HttpContext.RequestAborted);
    });

    /// <summary>Queues the OHS safety dossier (pdf) for a period of up to 366 days (default: last 90 days).</summary>
    [HttpPost("compliance/report-jobs")]
    [ProducesResponseType(typeof(ReportJobResource), StatusCodes.Status202Accepted)]
    public Task<ActionResult<ReportJobResource>> QueueOhs(string storeId, QueueOhsReportResource? body) => Queue(actor =>
    {
        var now = DateTime.UtcNow;
        var interval = body?.From == null && body?.To == null
            ? new ExplicitUtcInterval(now.AddDays(-90), now)
            : ExplicitUtcInterval.Parse(body.From, body.To, 366);
        return jobs.Handle(new QueueOhsReportCommand(actor.Id, storeId, interval.FromUtc, interval.ToUtc), HttpContext.RequestAborted);
    });

    /// <summary>Status of one report job: QUEUED, PROCESSING, COMPLETED (with downloadUrl) or FAILED (with error).</summary>
    [HttpGet("report-jobs/{jobId}")]
    public async Task<ActionResult<ReportJobResource>> Get(string storeId, string jobId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { return Ok(await jobs.Handle(new GetReportJobQuery(actor.Id, storeId, jobId), HttpContext.RequestAborted)); }
        catch (HierarchyNotFoundException e) { return NotFound(ErrorBodies.Coded("Resource not found.", e.ErrorCode)); }
    }

    /// <summary>Report jobs of the store, newest first. Filters: kind=ENERGY|OHS, status=QUEUED|PROCESSING|COMPLETED|FAILED.</summary>
    [HttpGet("report-jobs")]
    public async Task<ActionResult<PagedResult<ReportJobResource>>> List(string storeId, [FromQuery] PageRequest paging,
        [FromQuery] string? kind = null, [FromQuery] string? status = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            return Ok(await jobs.Handle(new ListReportJobsQuery(actor.Id, storeId, kind, status, paging.Page, paging.PageSize), HttpContext.RequestAborted));
        }
        catch (HierarchyNotFoundException e) { return NotFound(ErrorBodies.Coded("Resource not found.", e.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }

    private async Task<ActionResult<ReportJobResource>> Queue(Func<User, Task<(ReportJobResource Job, bool Created)>> action)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            var (job, created) = await action(actor);
            Response.Headers.Location = job.StatusUrl;
            return created ? Accepted(job.StatusUrl, job) : Ok(job);
        }
        catch (HierarchyNotFoundException e) { return NotFound(ErrorBodies.Coded("Resource not found.", e.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}
