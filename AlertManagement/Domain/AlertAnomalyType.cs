using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.AlertManagement.Domain;

/// <summary>
///     Alert vocabulary for anomalies: the platform-wide <see cref="AnomalyTypes"/> codes.
///     CURRENT_LEAKAGE, OVERCURRENT and VOLTAGE_SAG are the electrical hazards staff must react to first.
/// </summary>
public static class AlertAnomalyType
{
    public const string CurrentLeakage = AnomalyTypes.CurrentLeakage;
    public const string Overcurrent = AnomalyTypes.Overcurrent;
    public const string VoltageSag = AnomalyTypes.VoltageSag;
    public const string VoltageSwell = AnomalyTypes.VoltageSwell;
    public const string ShortCircuitRisk = AnomalyTypes.ShortCircuitRisk;
    public const string Overconsumption = AnomalyTypes.Overconsumption;
    public const string LowPowerFactor = AnomalyTypes.LowPowerFactor;
    public const string AbnormalFrequency = AnomalyTypes.AbnormalFrequency;
    public const string ConnectionLost = AnomalyTypes.ConnectionLost;
    public const string UnusualConsumption = AnomalyTypes.UnusualConsumption;
    public const string MoistureHazard = AnomalyTypes.MoistureHazard;
    public const string HighTemperature = AnomalyTypes.HighTemperature;
    public const string ManualReport = AnomalyTypes.ManualReport;

    /// <summary>Maps a detector anomaly name (or an already normalized code) to the alert code.</summary>
    public static string FromDetection(string detected) => detected == ManualReport
        ? throw new ArgumentException("Unknown anomaly type.")
        : AnomalyTypes.Normalize(detected);
}
