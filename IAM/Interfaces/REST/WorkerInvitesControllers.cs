using System.ComponentModel.DataAnnotations;
using Hampcoders.Electrolink.API.IAM.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST;

/// <param name="Dni">Exactly 8 digits.</param>
/// <param name="Pin">Exactly 4 digits.</param>
/// <param name="RoleLabel">Optional job label shown to the manager, up to 60 characters.</param>
public sealed record JoinStoreAsWorkerResource(string? InviteCode, string? FullName, string? Email, string? Dni, string? Pin, string? RoleLabel = null);

public sealed record WorkerJoinUserResource(string Id, string Email, string Role);
public sealed record WorkerJoinProfileResource(string UserId, string Dni, string FullName, string Email, string StoreId, string StoreName, string? RoleLabel);

/// <param name="AccessToken">Bearer token; <c>Token</c> repeats it so the worker sign-in parser can be reused.</param>
/// <param name="ExpiresIn">Access token lifetime in seconds.</param>
public sealed record WorkerJoinSessionResource(string AccessToken, string Token, string RefreshToken, int ExpiresIn, string TokenType,
    string UserId, string FullName, string StoreId, string Role, WorkerJoinUserResource User, WorkerJoinProfileResource Worker);

/// <summary>The store's worker invite (code + QR), shown by the manager on the web Shifts view.</summary>
[ApiController, HumanAuthorize, RequireAccessRole(AccessRole.Manager, AccessRole.Admin, AccessRole.SuperAdmin)]
[Route("api/v1/stores/{storeId}/worker-invite")]
[Produces("application/json")]
public sealed class StoreWorkerInviteController(WorkerOnboardingService onboarding) : ControllerBase
{
    /// <summary>Active invite; issues a new one when there is none or it expired.</summary>
    [HttpGet]
    public Task<IActionResult> Get(string storeId) => Run(actor => onboarding.Handle(new GetStoreWorkerInviteQuery(actor.Id, storeId), HttpContext.RequestAborted));

    /// <summary>Revokes the active invite and issues a fresh code.</summary>
    [HttpPost("rotate")]
    public Task<IActionResult> Rotate(string storeId) => Run(actor => onboarding.Handle(new RotateStoreWorkerInviteCommand(actor.Id, storeId), HttpContext.RequestAborted));

    private async Task<IActionResult> Run(Func<User, Task<StoreWorkerInviteResource>> action)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { return Ok(await action(actor)); }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound)); }
    }
}

/// <summary>Public QR onboarding of kitchen workers (mobile).</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/auth/workers")]
[Produces("application/json")]
public sealed class WorkerSelfRegistrationController(WorkerOnboardingService onboarding) : ControllerBase
{
    /// <summary>Checks a scanned or typed code (case-insensitive). 404 unknown; 410 expired or rotated.</summary>
    [HttpGet("invite/{inviteCode}")]
    [AllowAnonymous]
    public async Task<IActionResult> Preview(string inviteCode)
    {
        try { return Ok(await onboarding.Preview(inviteCode, HttpContext.RequestAborted)); }
        catch (InviteInvalidOrExpiredException e) { return Invalid(e); }
    }

    /// <summary>Creates the worker account and returns a signed-in session (201).</summary>
    [HttpPost("join")]
    [AllowAnonymous]
    public async Task<IActionResult> Join([FromBody] JoinStoreAsWorkerResource body)
    {
        try
        {
            var s = await onboarding.Handle(new JoinStoreAsWorkerCommand(body.InviteCode, body.FullName, body.Email, body.Dni, body.Pin, body.RoleLabel),
                HttpContext.RequestAborted);
            var w = s.Worker.Worker!;
            return StatusCode(StatusCodes.Status201Created, new WorkerJoinSessionResource(s.Token, s.Token, s.RefreshToken, (int)s.ExpiresIn.TotalSeconds,
                "Bearer", s.Worker.Id.Value, w.FullName, w.StoreId, "WORKER", new(s.Worker.Id.Value, s.Worker.Email.Value, "WORKER"),
                new(s.Worker.Id.Value, w.Dni, w.FullName, s.Worker.Email.Value, w.StoreId, s.StoreName, w.RoleLabel)));
        }
        catch (InviteInvalidOrExpiredException e) { return Invalid(e); }
        catch (FieldValidationException e) { return BadRequest(ErrorBodies.Field(e)); }
        catch (WorkerAlreadyExistsException e) { return Conflict(ErrorBodies.Coded(e.Message, e.ErrorCode)); }
        catch (EmailAlreadyInUseException) { return Conflict(ErrorBodies.EmailAlreadyRegistered()); }
    }

    private ObjectResult Invalid(InviteInvalidOrExpiredException e) =>
        StatusCode(e.Known ? StatusCodes.Status410Gone : StatusCodes.Status404NotFound, ErrorBodies.Coded(e.Message, e.ErrorCode));
}
