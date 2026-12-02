using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.REST;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
/// <param name="DeviceId">Id of an active device registered to the same store (see /stores/{storeId}/devices).</param>
public sealed record LinkEquipmentDeviceResource([Required, StringLength(36)] string DeviceId);

[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/areas/{areaId}/equipment/{equipmentId}")]
public sealed class EquipmentDeviceController(EquipmentTelemetryService telemetry) : ControllerBase
{
    [HttpPost("device-binding")]
    public Task<ActionResult<DeviceBindingResource>> Link(string storeId, string areaId, string equipmentId, LinkEquipmentDeviceResource body) =>
        Execute(actor => telemetry.Link(actor, storeId, areaId, equipmentId, body.DeviceId, HttpContext.RequestAborted),
            value => CreatedAtAction(nameof(GetBinding), new { storeId, areaId, equipmentId }, value));
    /// <summary>Unbinds the sensor (also a decommissioned one). 204; 409 SENSOR_NOT_BOUND when nothing is bound.</summary>
    [HttpDelete("device-binding")]
    public async Task<IActionResult> Unlink(string storeId, string areaId, string equipmentId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            await telemetry.Unlink(actor.Id, storeId, areaId, equipmentId, HttpContext.RequestAborted);
            return NoContent();
        }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (StateConflictException e) { return Conflict(ErrorBodies.Coded(e.Message, e.ErrorCode)); }
    }
    [HttpGet("device-binding")]
    public Task<ActionResult<DeviceBindingResource>> GetBinding(string storeId, string areaId, string equipmentId) =>
        Execute(actor => telemetry.GetBinding(actor, storeId, areaId, equipmentId, HttpContext.RequestAborted));
    [HttpGet("telemetry")]
    public Task<ActionResult<EquipmentTelemetryResource>> GetState(string storeId, string areaId, string equipmentId) =>
        Execute(actor => telemetry.GetState(actor, storeId, areaId, equipmentId, HttpContext.RequestAborted));
    /// <summary>Stored samples in [from, to), ordered by capture then reading ID. Explicit offsets required.</summary>
    [HttpGet("measurements")]
    public Task<ActionResult<PagedResult<MeasurementHistoryResource>>> GetHistory(string storeId, string areaId, string equipmentId,
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] PageRequest? paging = null) =>
        Execute(actor => telemetry.GetHistory(actor, storeId, areaId, equipmentId,
            MeasurementHistoryQuery.Parse(from, to, (paging ??= new()).Page, paging.PageSize), HttpContext.RequestAborted));
    /// <summary>
    ///     Chart-ready history of [from, to) (up to 366 days) aggregated server-side into at most <c>buckets</c> time buckets
    ///     (default 120, max 500): avg/min/max per metric and the anomaly count. Use it instead of paging raw samples.
    /// </summary>
    [HttpGet("measurements/series")]
    public Task<ActionResult<MeasurementSeriesResource>> GetSeries(string storeId, string areaId, string equipmentId,
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] int? buckets = null) =>
        Execute(actor => telemetry.GetSeries(actor, storeId, areaId, equipmentId,
            MeasurementSeriesQuery.Parse(from, to, buckets), HttpContext.RequestAborted));
    private async Task<ActionResult<T>> Execute<T>(Func<UserId, Task<T>> action, Func<T, ActionResult<T>>? created = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { var value = await action(actor.Id); return created != null ? created(value) : Ok(value); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (EquipmentAccessException e) { return StatusCode(403, new { message = e.Message }); }
        catch (EquipmentConflictException e) { return Conflict(new { message = e.Message }); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
