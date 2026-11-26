namespace Hampcoders.Electrolink.API.Shared.Domain.Energy;

/// <summary>Instantaneous active power of one equipment at a capture time (UTC).</summary>
public sealed record PowerSample(string EquipmentId, DateTime CapturedAtUtc, double ActivePowerKw);
