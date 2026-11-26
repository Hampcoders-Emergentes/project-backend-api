using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IoTDevices.Interfaces.ACL;

/// <summary>A device whose X-Device-Key was verified. Stored in <c>HttpContext.Items[ItemKey]</c> for the request.</summary>
public sealed record AuthenticatedDevice(string DeviceId, string StoreId)
{
    public const string ItemKey = "Device";
}

/// <summary>Outbound port implemented by IoT Device Management: verifies a presented device key.</summary>
public interface IDeviceCredentialAuthenticator
{
    /// <summary>Null when the key is malformed, unknown, revoked or belongs to a decommissioned device.</summary>
    Task<AuthenticatedDevice?> AuthenticateAsync(string presentedKey, CancellationToken ct);
}
