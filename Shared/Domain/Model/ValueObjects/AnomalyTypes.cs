namespace Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

/// <summary>
///     The one anomaly vocabulary of the platform (UPPER_SNAKE_CASE). Telemetry readings, live grid status, alerts, n8n
///     webhooks and SignalR events all carry these codes, so a client can compare them across endpoints.
/// </summary>
public static class AnomalyTypes
{
    public const string CurrentLeakage = "CURRENT_LEAKAGE";
    public const string Overcurrent = "OVERCURRENT";
    public const string VoltageSag = "VOLTAGE_SAG";
    public const string VoltageSwell = "VOLTAGE_SWELL";
    public const string HighTemperature = "HIGH_TEMPERATURE";
    /// <summary>High humidity or water detected near an electrical panel.</summary>
    public const string MoistureHazard = "MOISTURE_HAZARD";
    public const string ConnectionLost = "CONNECTION_LOST";
    public const string UnusualConsumption = "UNUSUAL_CONSUMPTION";
    public const string ShortCircuitRisk = "SHORT_CIRCUIT_RISK";
    public const string Overconsumption = "OVERCONSUMPTION";
    public const string LowPowerFactor = "LOW_POWER_FACTOR";
    public const string AbnormalFrequency = "ABNORMAL_FREQUENCY";
    /// <summary>Anomaly reported by a person (noise, sparks, smell...), not by a sensor. Alerts only.</summary>
    public const string ManualReport = "MANUAL_REPORT";

    public static readonly IReadOnlyList<string> All =
    [
        CurrentLeakage, Overcurrent, VoltageSag, VoltageSwell, HighTemperature, MoistureHazard, ConnectionLost, UnusualConsumption,
        ShortCircuitRisk, Overconsumption, LowPowerFactor, AbnormalFrequency, ManualReport
    ];

    /// <summary>
    ///     Maps a detector name (e.g. <c>CurrentLeakage</c>, <c>VoltageSpike</c>), a legacy code (<c>OVERVOLTAGE</c>) or an
    ///     already canonical code to the canonical code.
    /// </summary>
    /// <exception cref="ArgumentException">Unknown anomaly type.</exception>
    public static string Normalize(string detected) => detected switch
    {
        "CurrentLeakage" or CurrentLeakage => CurrentLeakage,
        "Overcurrent" or Overcurrent => Overcurrent,
        "VoltageSag" or VoltageSag => VoltageSag,
        "VoltageSpike" or "VoltageSwell" or "OVERVOLTAGE" or VoltageSwell => VoltageSwell,
        "HighTemperature" or HighTemperature => HighTemperature,
        "MoistureHazard" or MoistureHazard => MoistureHazard,
        "ConnectionLost" or ConnectionLost => ConnectionLost,
        "UnusualConsumptionPattern" or "UnusualConsumption" or UnusualConsumption => UnusualConsumption,
        "ShortCircuitRisk" or ShortCircuitRisk => ShortCircuitRisk,
        "SustainedOverconsumption" or Overconsumption => Overconsumption,
        "PowerFactorDegradation" or LowPowerFactor => LowPowerFactor,
        "AbnormalFrequency" or AbnormalFrequency => AbnormalFrequency,
        ManualReport => ManualReport,
        _ => throw new ArgumentException("Unknown anomaly type.")
    };

    /// <summary><see cref="Normalize"/> that keeps null as null.</summary>
    public static string? NormalizeOrNull(string? detected) => detected == null ? null : Normalize(detected);
}
