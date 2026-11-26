using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.Idempotency;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.REST;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterCertificateResource(
    [Required, StringLength(120)] string TechnicianName,
    [Required, StringLength(60)] string CertificationNumber,
    [StringLength(1000)] string? WorkDescription,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    [StringLength(500)] string? DocumentFileUrl);

/// <summary>Maintenance certificates issued by external technicians (US32) and their expirations (US34).</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}")]
[Produces("application/json")]
public sealed class MaintenanceCertificatesController(MaintenanceCertificateService certificates) : ControllerBase
{
    /// <summary>Registers the signed record of a maintenance performed by a certified technician.</summary>
    [HttpPost("equipment/{equipmentId}/certificates")]
    [IdempotentEndpoint]
    [ProducesResponseType(typeof(MaintenanceCertificateResource), StatusCodes.Status201Created)]
    public Task<ActionResult<MaintenanceCertificateResource>> Register(string storeId, string equipmentId, RegisterCertificateResource body) =>
        Execute(actor => certificates.Handle(new RegisterCertificateCommand(actor.Id, storeId, equipmentId, body.TechnicianName, body.CertificationNumber,
                body.WorkDescription, body.IssuedAt, body.ExpiresAt, body.DocumentFileUrl), HttpContext.RequestAborted),
            value => Created($"/api/v1/stores/{storeId}/equipment/{equipmentId}/certificates", value));

    [HttpGet("equipment/{equipmentId}/certificates")]
    public Task<ActionResult<PagedResponse<MaintenanceCertificateResource>>> List(string storeId, string equipmentId, [FromQuery] PageRequest paging) =>
        Execute(async actor => PagedResponse.From(await certificates.Handle(new ListCertificatesQuery(actor.Id, storeId, equipmentId), HttpContext.RequestAborted),
            paging));

    /// <summary>
    ///     Certificates expiring within <paramref name="withinDays"/> days (or already expired) and equipment with no
    ///     certificate. Store managers are also warned automatically at 30 days, 15 days and on expiry.
    /// </summary>
    [HttpGet("compliance/expirations")]
    public Task<ActionResult<CertificateExpirationsResource>> Expirations(string storeId, [FromQuery] int withinDays = 30) =>
        Execute(actor => certificates.Handle(new GetCertificateExpirationsQuery(actor.Id, storeId, withinDays), HttpContext.RequestAborted));

    private async Task<ActionResult<T>> Execute<T>(Func<User, Task<T>> action, Func<T, ActionResult<T>>? created = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { var value = await action(actor); return created != null ? created(value) : Ok(value); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (CertificateConflictException e) { return Conflict(new { message = e.Message }); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
