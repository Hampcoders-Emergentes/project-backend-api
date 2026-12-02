using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IoTDevices.Application;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.IoTDevices.Interfaces.REST;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterDeviceResource([Required, StringLength(100)] string SerialNumber, [StringLength(40)] string? FirmwareVersion);

/// <summary>Store manager view of the store's ESP32 devices. The device key is returned only on register and rotation.</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/devices")]
[Produces("application/json")]
public sealed class StoreDevicesController(DeviceRegistryService registry) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(DeviceCredentialResource), StatusCodes.Status201Created)]
    public Task<ActionResult<DeviceCredentialResource>> Register(string storeId, RegisterDeviceResource body) =>
        Execute(actor => registry.Register(actor, storeId, body.SerialNumber, body.FirmwareVersion, HttpContext.RequestAborted),
            value => CreatedAtAction(nameof(Get), new { storeId, deviceId = value.Device.Id }, value));

    [HttpGet]
    public Task<ActionResult<IReadOnlyList<DeviceResource>>> List(string storeId) =>
        Execute(actor => registry.List(actor, storeId, HttpContext.RequestAborted));

    [HttpGet("{deviceId}")]
    public Task<ActionResult<DeviceResource>> Get(string storeId, string deviceId) =>
        Execute(actor => registry.Get(actor, storeId, deviceId, HttpContext.RequestAborted));

    /// <summary>Issues a new device key; the previous one stops working immediately.</summary>
    [HttpPost("{deviceId}/key-rotation")]
    public Task<ActionResult<DeviceCredentialResource>> RotateKey(string storeId, string deviceId) =>
        Execute(actor => registry.RotateKey(actor, storeId, deviceId, HttpContext.RequestAborted));

    /// <summary>
    ///     Shows the current device key again (manager of the store only, audited, never cached). 409 when the key was issued
    ///     before recovery existed or key encryption is not configured: rotate the key instead.
    /// </summary>
    [HttpGet("{deviceId}/key")]
    [ProducesResponseType(typeof(DeviceCredentialResource), StatusCodes.Status200OK)]
    public Task<ActionResult<DeviceCredentialResource>> RevealKey(string storeId, string deviceId)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Execute(actor => registry.RevealKey(actor, storeId, deviceId, HttpContext.RequestAborted));
    }

    [HttpPost("{deviceId}/decommission")]
    public Task<ActionResult<DeviceResource>> Decommission(string storeId, string deviceId) =>
        Execute(actor => registry.Decommission(actor, storeId, deviceId, HttpContext.RequestAborted));

    private async Task<ActionResult<T>> Execute<T>(Func<UserId, Task<T>> action, Func<T, ActionResult<T>>? created = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { var value = await action(actor.Id); return created != null ? created(value) : Ok(value); }
        catch (DeviceNotFoundException e) { return NotFound(ErrorBodies.Coded(e.Message, ErrorCodes.ResourceNotFound)); }
        catch (DeviceConflictException e) { return Conflict(ErrorBodies.Coded(e.Message, ErrorCodes.Conflict)); }
        catch (InvalidOperationException e) { return Conflict(ErrorBodies.Coded(e.Message, ErrorCodes.BusinessRuleViolated)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}
