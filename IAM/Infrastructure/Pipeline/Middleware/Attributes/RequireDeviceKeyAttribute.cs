using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;

/// <summary>
///     The endpoint is called by an ESP32 device and authenticated only by its per-device <c>X-Device-Key</c>
///     (<c>&lt;deviceId&gt;.&lt;secret&gt;</c>). Human tokens are not accepted here.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireDeviceKeyAttribute : Attribute
{
    public const string HeaderName = "X-Device-Key";
}
