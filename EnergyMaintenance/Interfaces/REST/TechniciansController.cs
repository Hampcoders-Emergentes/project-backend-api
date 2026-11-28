using System.ComponentModel.DataAnnotations;
using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.REST;

public sealed record TechnicianRequestResource([Required] string FullName, [Required] string Specialty, string? Phone, string? Email,
    string? Company, string? CertificationNumber, DateOnly? CertificationExpiresOn, bool IsAvailable = true);

public sealed record TechnicianAvailabilityResource(bool IsAvailable);

/// <summary>External maintenance technicians of a store (contacts only; no ElectroLink accounts).</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/technicians")]
[Produces("application/json")]
public sealed class TechniciansController(TechnicianDirectoryService directory) : ControllerBase
{
    [HttpPost]
    public Task<IActionResult> Register(string storeId, TechnicianRequestResource body) =>
        Run(a => directory.Register(a.Id, storeId, Input(body), HttpContext.RequestAborted), created: true);

    /// <summary>Filters: specialty (ELECTRICAL, REFRIGERATION, HVAC, KITCHEN_EQUIPMENT, GENERAL), available.</summary>
    [HttpGet]
    public Task<IActionResult> List(string storeId, [FromQuery] string? specialty = null, [FromQuery] bool? available = null) =>
        Run(a => directory.List(a.Id, storeId, specialty, available, HttpContext.RequestAborted));

    [HttpPut("{technicianId}")]
    public Task<IActionResult> Update(string storeId, string technicianId, TechnicianRequestResource body) =>
        Run(a => directory.Update(a.Id, storeId, technicianId, Input(body), HttpContext.RequestAborted));

    /// <summary>204; 409 TECHNICIAN_ASSIGNED while the technician has an unresolved alert assigned.</summary>
    [HttpDelete("{technicianId}")]
    public async Task<IActionResult> Delete(string storeId, string technicianId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            await directory.Delete(actor.Id, storeId, technicianId, HttpContext.RequestAborted);
            return NoContent();
        }
        catch (HierarchyNotFoundException e) { return NotFound(ErrorBodies.Coded("Resource not found.", e.ErrorCode)); }
        catch (StateConflictException e) { return Conflict(ErrorBodies.Coded(e.Message, e.ErrorCode)); }
    }

    [HttpPut("{technicianId}/availability")]
    public Task<IActionResult> Availability(string storeId, string technicianId, TechnicianAvailabilityResource body) =>
        Run(a => directory.SetAvailability(a.Id, storeId, technicianId, body.IsAvailable, HttpContext.RequestAborted));

    private static TechnicianInput Input(TechnicianRequestResource b) => new(b.FullName, b.Specialty, b.Phone, b.Email, b.Company,
        b.CertificationNumber, b.CertificationExpiresOn, b.IsAvailable);

    private async Task<IActionResult> Run<T>(Func<User, Task<T>> action, bool created = false)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            var result = await action(actor);
            return created ? StatusCode(StatusCodes.Status201Created, result) : Ok(result);
        }
        catch (HierarchyNotFoundException e) { return NotFound(ErrorBodies.Coded("Resource not found.", e.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}
