using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using System.ComponentModel.DataAnnotations;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.Idempotency;
using Hampcoders.Electrolink.API.StoreAssets.Application;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.StoreAssets.Interfaces.REST;

public sealed record WorkerShiftHandoverResource([StringLength(2000)] string? Notes, DateOnly? ShiftDate);

/// <summary>Shift handover recorded from the worker's phone; the worker and store come from the token.</summary>
[ApiController, HumanAuthorize, WorkerAccess]
[Route("api/v1/workers/me/shift-handovers")]
[Produces("application/json")]
public sealed class WorkerShiftHandoversController(ShiftOperationsService shifts, IStoreAccessFacade stores) : ControllerBase
{
    /// <summary>Handovers of the worker's store (by every worker), newest first, in the standard pagination envelope.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<ShiftHandoverResource>>> History([FromQuery] PageRequest paging)
    {
        if (HttpContext.CurrentWorker() is not { } worker) return Unauthorized();
        var owner = await stores.OwnerOf(worker.StoreId, HttpContext.RequestAborted);
        if (owner == null) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            return Ok(await shifts.Handle(new ListShiftHandoversQuery(owner, worker.StoreId, paging.Page, paging.PageSize), HttpContext.RequestAborted));
        }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound)); }
    }

    /// <summary>
    ///     201 with the new handover. With an Idempotency-Key header (recommended for offline queues), a retry with the same
    ///     key returns 200 with the handover recorded the first time and Idempotent-Replayed: true, also after a server
    ///     restart. The same key with different notes or shift date returns 422 IDEMPOTENCY_KEY_REUSED.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<ShiftHandoverResource>> Record(WorkerShiftHandoverResource body,
        [FromHeader(Name = IdempotencyHeaders.Key)] string? idempotencyKey = null)
    {
        if (HttpContext.CurrentWorker() is not { } worker) return Unauthorized();
        var owner = await stores.OwnerOf(worker.StoreId, HttpContext.RequestAborted);
        if (owner == null) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            var command = new RecordShiftHandoverCommand(owner, worker.StoreId, worker.Dni, worker.FullName, body.ShiftDate, body.Notes,
                idempotencyKey);
            ShiftHandoverRecordResult result;
            try { result = await shifts.Record(command, HttpContext.RequestAborted); }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException) when (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                // A parallel retry with the same key won the unique index: answer with the handover it recorded.
                result = await shifts.Record(command, HttpContext.RequestAborted);
            }
            if (!result.Replayed) return StatusCode(StatusCodes.Status201Created, result.Handover);
            Response.Headers[IdempotencyHeaders.Replayed] = "true";
            return Ok(result.Handover);
        }
        catch (IdempotencyKeyReusedException e)
        {
            return UnprocessableEntity(ErrorBodies.Coded(e.Message, e.ErrorCode));
        }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}
