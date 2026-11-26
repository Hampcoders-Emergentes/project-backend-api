using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IoTDevices.Interfaces.ACL;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.Entities;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.REST;

/// <summary>
///     Telemetry ingestion for ESP32 devices posting directly over HTTPS (TS01, TS03). Authenticated by X-Device-Key;
///     every reading is evaluated by the deterministic threshold rules of the linked equipment.
/// </summary>
[ApiController, RequireDeviceKey]
[Route("api/v1/devices/me")]
[Produces("application/json")]
public sealed class DeviceTelemetryController(EquipmentTelemetryService telemetry, ILogger<DeviceTelemetryController> logger) : ControllerBase
{
    /// <summary>Stores one reading. Resending an identical reading returns 204 without a duplicate row.</summary>
    [HttpPost("readings")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Ingest(DeviceReadingResource body)
    {
        if (Device is not { } device) return Unauthorized();
        if (body.DeviceId != null && body.DeviceId != device.DeviceId) return DeviceMismatch(device);
        return await Execute(device, async () =>
        {
            await telemetry.Ingest(device.DeviceId, Input(body, ReadingSources.Live), HttpContext.RequestAborted);
            return NoContent();
        });
    }

    /// <summary>Replays buffered readings in one transaction; per-reading results are returned in request order.</summary>
    [HttpPost("readings/batch")]
    [ProducesResponseType(typeof(ReadingsBatchResultResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> IngestBatch(DeviceReadingsBatchResource body)
    {
        if (Device is not { } device) return Unauthorized();
        if (body.Readings.Any(r => r.DeviceId != null && r.DeviceId != device.DeviceId)) return DeviceMismatch(device);
        return await Execute(device, async () =>
        {
            var outcomes = await telemetry.IngestBatch(device.DeviceId,
                body.Readings.Select(r => Input(r, ReadingSources.Replay)).ToList(), HttpContext.RequestAborted);
            var results = outcomes.Select(o => new ReadingOutcomeResource(o.ReadingId, o.Status, o.Reason)).ToList();
            return Ok(new ReadingsBatchResultResource(Count(ReadingOutcome.Accepted), Count(ReadingOutcome.Duplicate),
                Count(ReadingOutcome.Conflict), Count(ReadingOutcome.Rejected), results));
            int Count(string status) => results.Count(r => r.Status == status);
        });
    }

    /// <summary>Current thresholds of the linked equipment (US18), pulled by the firmware for local evaluation.</summary>
    [HttpGet("thresholds")]
    [ProducesResponseType(typeof(DeviceThresholdResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Thresholds()
    {
        if (Device is not { } device) return Unauthorized();
        return await Execute(device, async () => Ok(await telemetry.Thresholds(device.DeviceId, HttpContext.RequestAborted)));
    }

    private AuthenticatedDevice? Device => HttpContext.Items[AuthenticatedDevice.ItemKey] as AuthenticatedDevice;

    private static DeviceReadingInput Input(DeviceReadingResource r, string defaultSource) => new(r.ReadingId, r.Timestamp!.Value,
        r.Voltage, r.Current, r.PowerFactor, r.Frequency, r.Source ?? defaultSource, r.LeakageCurrentAmps, r.RelativeHumidityPercent,
        r.PanelSurfaceMoistureDetected);

    private BadRequestObjectResult DeviceMismatch(AuthenticatedDevice device)
    {
        logger.LogWarning("[Telemetry] Device {DeviceId} sent a reading for another device id", device.DeviceId);
        return BadRequest(ErrorBodies.Coded("deviceId does not match the authenticated device.", ErrorCodes.ValidationFailed));
    }

    private async Task<IActionResult> Execute(AuthenticatedDevice device, Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (DeviceNotLinkedException e) { return Conflict(ErrorBodies.Coded(e.Message, ErrorCodes.BusinessRuleViolated)); }
        catch (EquipmentAccessException e) { return StatusCode(StatusCodes.Status403Forbidden, ErrorBodies.Coded(e.Message, ErrorCodes.Forbidden)); }
        catch (EquipmentConflictException e) { return Conflict(ErrorBodies.Coded(e.Message, ErrorCodes.Conflict)); }
        catch (ArgumentException e)
        {
            // TS01 scenario 2: the measurement is discarded and the reason logged.
            logger.LogInformation("[Telemetry] Reading from {DeviceId} rejected: {Reason}", device.DeviceId, e.Message);
            return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed));
        }
    }
}
