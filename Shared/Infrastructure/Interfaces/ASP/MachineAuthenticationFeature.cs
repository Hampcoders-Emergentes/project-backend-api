using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP;

/// <summary>
///     Set by the IAM pipeline after it has verified a machine credential (an ESP32 device key or the internal API key).
///     Records who called, never the credential itself. Rate limiting and auditing read it.
/// </summary>
public sealed class MachineAuthenticationFeature(string kind, string subject)
{
    public const string Device = "device";
    public const string Internal = "internal";

    public string Kind { get; } = kind;
    public string Subject { get; } = subject;
}
