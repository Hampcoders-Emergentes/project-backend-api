using System.ComponentModel.DataAnnotations;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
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
    [HttpPost]
    public async Task<ActionResult<ShiftHandoverResource>> Record(WorkerShiftHandoverResource body)
    {
        if (HttpContext.CurrentWorker() is not { } worker) return Unauthorized();
        var owner = await stores.OwnerOf(worker.StoreId, HttpContext.RequestAborted);
        if (owner == null) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try
        {
            var handover = await shifts.Handle(new RecordShiftHandoverCommand(owner, worker.StoreId, worker.Dni, worker.FullName, body.ShiftDate,
                body.Notes), HttpContext.RequestAborted);
            return StatusCode(StatusCodes.Status201Created, handover);
        }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}
