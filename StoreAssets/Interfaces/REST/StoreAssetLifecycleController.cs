using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.StoreAssets.Application;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.StoreAssets.Interfaces.REST;

/// <param name="Name">New name, or null to keep it.</param>
/// <param name="Address">New address, or null to keep it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateStoreResource([StringLength(120)] string? Name, [StringLength(300)] string? Address);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RenameHierarchyResource([Required, StringLength(120)] string Name);

/// <summary>
///     Rename and delete stores, areas and equipment of the manager's stores. Deletion is soft (history is kept) and answers
///     409 while something still depends on the asset: ACTIVE_CRITICAL_ALERTS, SENSOR_BOUND or HAS_DEPENDENTS.
/// </summary>
[ApiController]
[Route("api/v1/stores/{storeId}")]
[Produces("application/json")]
[HumanAuthorize]
public sealed class StoreAssetLifecycleController(StoreAssetLifecycleService lifecycle) : ControllerBase
{
    [HttpPatch]
    public Task<IActionResult> UpdateStore(string storeId, UpdateStoreResource body) =>
        Run(actor => lifecycle.UpdateStore(actor, storeId, body.Name, body.Address, HttpContext.RequestAborted));

    /// <summary>204. Requires no areas, no active devices and no worker accounts left in the store.</summary>
    [HttpDelete]
    public Task<IActionResult> DeleteStore(string storeId) =>
        Run(async actor => { await lifecycle.DeleteStore(actor, storeId, HttpContext.RequestAborted); return (object?)null; });

    [HttpPatch("areas/{areaId}")]
    public Task<IActionResult> RenameArea(string storeId, string areaId, RenameHierarchyResource body) =>
        Run(actor => lifecycle.RenameArea(actor, storeId, areaId, body.Name, HttpContext.RequestAborted));

    /// <summary>204. Requires no equipment left in the area.</summary>
    [HttpDelete("areas/{areaId}")]
    public Task<IActionResult> DeleteArea(string storeId, string areaId) =>
        Run(async actor => { await lifecycle.DeleteArea(actor, storeId, areaId, HttpContext.RequestAborted); return (object?)null; });

    [HttpPatch("areas/{areaId}/equipment/{equipmentId}")]
    public Task<IActionResult> RenameEquipment(string storeId, string areaId, string equipmentId, RenameHierarchyResource body) =>
        Run(actor => lifecycle.RenameEquipment(actor, storeId, areaId, equipmentId, body.Name, HttpContext.RequestAborted));

    /// <summary>204. Requires no active critical alert and no bound sensor.</summary>
    [HttpDelete("areas/{areaId}/equipment/{equipmentId}")]
    public Task<IActionResult> DeleteEquipment(string storeId, string areaId, string equipmentId) =>
        Run(async actor => { await lifecycle.DeleteEquipment(actor, storeId, areaId, equipmentId, HttpContext.RequestAborted); return (object?)null; });

    private async Task<IActionResult> Run<T>(Func<UserId, Task<T>> action)
    {
        if (HttpContext.Items["User"] is not User user) return Unauthorized();
        try
        {
            var result = await action(user.Id);
            return result is null ? NoContent() : Ok(result);
        }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (StateConflictException conflict) { return Conflict(ErrorBodies.Coded(conflict.Message, conflict.ErrorCode)); }
        catch (ArgumentException error) { return BadRequest(ErrorBodies.Coded(error.Message, ErrorCodes.ValidationFailed)); }
    }
}
