using System.ComponentModel.DataAnnotations;
using Hampcoders.Electrolink.API.IAM.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST;

public sealed record WorkerSignInResource([Required, StringLength(8, MinimumLength = 8)] string Dni, [Required, StringLength(4, MinimumLength = 4)] string Pin);

/// <param name="Role">Always WORKER.</param>
public sealed record AuthenticatedWorkerResource(string UserId, string FullName, string StoreId, string Role, string Token, string RefreshToken);

public sealed record ProvisionWorkerResource([Required] string Dni, [Required] string FullName, [Required] string Pin);
public sealed record ResetWorkerPinResource([Required] string Pin);
public sealed record RenameWorkerResource([Required] string FullName);

public sealed record WorkerMeResource(string UserId, string Dni, string FullName, string StoreId, string StoreName);

/// <summary>Mobile sign-in of kitchen workers: DNI + 4-digit PIN (US35, TS05).</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/auth/worker")]
[Produces("application/json")]
public sealed class WorkerAuthenticationController(WorkerAccountService workers) : ControllerBase
{
    /// <summary>Returns a store-scoped token (role WORKER, claim storeId, auth_type PIN). 5 wrong PINs lock the account for 15 minutes (423).</summary>
    [HttpPost("sign-in")]
    [AllowAnonymous]
    public async Task<IActionResult> SignIn(WorkerSignInResource body)
    {
        try
        {
            var session = await workers.Handle(new WorkerSignInCommand(body.Dni, body.Pin));
            var w = session.Worker.Worker!;
            return Ok(new AuthenticatedWorkerResource(session.Worker.Id.Value, w.FullName, w.StoreId, "WORKER", session.Token, session.RefreshToken));
        }
        catch (InvalidCredentialsException) { return Unauthorized(ErrorBodies.Coded("Invalid DNI or PIN.", ErrorCodes.Unauthenticated)); }
        catch (InactiveAccountException) { return StatusCode(StatusCodes.Status403Forbidden, ErrorBodies.AccountNotActive()); }
        catch (WorkerAccountLockedException e)
        {
            Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling((e.LockedUntilUtc - DateTime.UtcNow).TotalSeconds)).ToString();
            return StatusCode(StatusCodes.Status423Locked, new { message = e.Message, errorCode = ErrorCodes.AccountLocked, lockedUntilUtc = e.LockedUntilUtc });
        }
    }
}

/// <summary>Worker accounts of a store, managed by its owner (web).</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/workers")]
[Produces("application/json")]
public sealed class StoreWorkersController(WorkerAccountService workers) : ControllerBase
{
    [HttpPost]
    public Task<IActionResult> Provision(string storeId, ProvisionWorkerResource body) => Run(actor =>
        workers.Handle(new ProvisionWorkerCommand(actor.Id, storeId, body.Dni, body.FullName, body.Pin), HttpContext.RequestAborted), created: true);

    [HttpGet]
    public async Task<IActionResult> List(string storeId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { return Ok(await workers.Handle(new ListStoreWorkersQuery(actor.Id, storeId), HttpContext.RequestAborted)); }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound)); }
    }

    /// <summary>Sets a new PIN and unlocks the account.</summary>
    [HttpPut("{workerId}/pin")]
    public Task<IActionResult> ResetPin(string storeId, string workerId, ResetWorkerPinResource body) => Run(actor =>
        workers.Handle(new ResetWorkerPinCommand(actor.Id, storeId, workerId, body.Pin), HttpContext.RequestAborted));

    [HttpPatch("{workerId}")]
    public Task<IActionResult> Rename(string storeId, string workerId, RenameWorkerResource body) => Run(actor =>
        workers.Handle(new RenameWorkerCommand(actor.Id, storeId, workerId, body.FullName), HttpContext.RequestAborted));

    /// <summary>Deletes the worker account and ends its sessions (204). History keeps the worker's DNI and name.</summary>
    [HttpDelete("{workerId}")]
    public async Task<IActionResult> Delete(string storeId, string workerId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            await workers.Handle(new DeleteWorkerCommand(actor.Id, storeId, workerId), HttpContext.RequestAborted);
            return NoContent();
        }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound)); }
        catch (WorkerNotFoundException e) { return NotFound(ErrorBodies.Coded(e.Message, ErrorCodes.ResourceNotFound)); }
    }

    [HttpPost("{workerId}/deactivation")]
    public Task<IActionResult> Deactivate(string storeId, string workerId) => Run(actor =>
        workers.Handle(new ChangeWorkerStatusCommand(actor.Id, storeId, workerId, false), HttpContext.RequestAborted));

    [HttpPost("{workerId}/activation")]
    public Task<IActionResult> Activate(string storeId, string workerId) => Run(actor =>
        workers.Handle(new ChangeWorkerStatusCommand(actor.Id, storeId, workerId, true), HttpContext.RequestAborted));

    private async Task<IActionResult> Run(Func<User, Task<WorkerAccountResource>> action, bool created = false)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            var result = await action(actor);
            return created ? StatusCode(StatusCodes.Status201Created, result) : Ok(result);
        }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound)); }
        catch (WorkerNotFoundException e) { return NotFound(ErrorBodies.Coded(e.Message, ErrorCodes.ResourceNotFound)); }
        catch (WorkerAlreadyRegisteredException e) { return Conflict(ErrorBodies.Coded(e.Message, ErrorCodes.WorkerAlreadyRegistered)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}

/// <summary>The signed-in worker (mobile).</summary>
[ApiController, HumanAuthorize, WorkerAccess]
[Route("api/v1/workers/me")]
[Produces("application/json")]
public sealed class WorkerMeController(IStoreAccessFacade stores) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        if (HttpContext.CurrentWorker() is not { } worker) return Unauthorized();
        var storeName = await stores.StoreName(worker.StoreId, HttpContext.RequestAborted) ?? worker.StoreId;
        return Ok(new WorkerMeResource(worker.UserId.Value, worker.Dni, worker.FullName, worker.StoreId, storeName));
    }
}
