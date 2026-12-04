using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.Analytics.Interfaces.REST;

/// <param name="StaffCode">Code recorded on each checklist as inspectorStaffId (DNI, employee code...). Unique per store, case-insensitive.</param>
/// <param name="IsDefault">Use this inspector when a checklist names none. Marking one moves the flag away from the previous default.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveChecklistInspectorResource(
    [Required, StringLength(60)] string StaffCode,
    [Required, StringLength(120, MinimumLength = 2)] string FullName,
    [StringLength(120)] string? JobTitle,
    bool IsDefault = false);

/// <summary>People who perform the weekly safety inspection of a store, saved once and reused by every checklist.</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/compliance/inspectors")]
[Produces("application/json")]
public sealed class ChecklistInspectorsController(ChecklistInspectorService inspectors) : ControllerBase
{
    /// <summary>All saved inspectors of the store, default first then by name. A plain array (at most 50).</summary>
    [HttpGet]
    public Task<ActionResult<IReadOnlyList<ChecklistInspectorResource>>> List(string storeId) =>
        Execute(actor => inspectors.Handle(new ListChecklistInspectorsQuery(actor.Id, storeId), HttpContext.RequestAborted));

    /// <summary>Saves an inspector. The first one becomes the default.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ChecklistInspectorResource), StatusCodes.Status201Created)]
    public Task<ActionResult<ChecklistInspectorResource>> Create(string storeId, SaveChecklistInspectorResource body) =>
        Execute(actor => inspectors.Handle(new SaveChecklistInspectorCommand(actor.Id, storeId, null, body.StaffCode, body.FullName, body.JobTitle,
                body.IsDefault), HttpContext.RequestAborted),
            value => Created($"/api/v1/stores/{storeId}/compliance/inspectors/{value.Id}", value));

    /// <summary>Replaces the data of an inspector. Past checklists keep the code and name they were signed with.</summary>
    [HttpPut("{inspectorId}")]
    public Task<ActionResult<ChecklistInspectorResource>> Update(string storeId, string inspectorId, SaveChecklistInspectorResource body) =>
        Execute(actor => inspectors.Handle(new SaveChecklistInspectorCommand(actor.Id, storeId, inspectorId, body.StaffCode, body.FullName,
            body.JobTitle, body.IsDefault), HttpContext.RequestAborted));

    /// <summary>Removes an inspector. Past checklists are not affected.</summary>
    [HttpDelete("{inspectorId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(string storeId, string inspectorId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            await inspectors.Handle(new DeleteChecklistInspectorCommand(actor.Id, storeId, inspectorId), HttpContext.RequestAborted);
            return NoContent();
        }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
    }

    private async Task<ActionResult<T>> Execute<T>(Func<User, Task<T>> action, Func<T, ActionResult<T>>? created = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { var value = await action(actor); return created != null ? created(value) : Ok(value); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (ComplianceConflictException e) { return Conflict(e.ErrorCode == null ? new { message = e.Message } : ErrorBodies.Coded(e.Message, e.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
