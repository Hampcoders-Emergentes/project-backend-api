using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace Hampcoders.Electrolink.API.IoTDevices.Interfaces.REST;

/// <summary>Device-facing liveness endpoint for idle periods (readings already count as heartbeats).</summary>
[ApiController, RequireDeviceKey]
[Route("api/v1/devices/me")]
public sealed class DeviceHeartbeatController : ControllerBase
{
    /// <summary>The heartbeat is recorded while the X-Device-Key is authenticated; nothing else to do here.</summary>
    [HttpPost("heartbeat")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Heartbeat() => NoContent();
}
