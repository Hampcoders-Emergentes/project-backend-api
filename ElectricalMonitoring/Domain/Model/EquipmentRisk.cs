using System.Globalization;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;

/// <summary>Operational risk of one piece of equipment, as shown to store staff.</summary>
public static class EquipmentRiskLevel
{
    public const string Safe = "SAFE";
    public const string Warning = "WARNING";
    public const string CriticalRisk = "CRITICAL_RISK";
    public const string Disconnected = "DISCONNECTED";
    public const string Unknown = "UNKNOWN";

    /// <summary>Higher is worse; used to order equipment and to derive the store-wide status.</summary>
    public static int Rank(string level) => level switch
    {
        CriticalRisk => 4, Disconnected => 3, Warning => 2, Unknown => 1, _ => 0
    };
}

/// <summary>Latest electrical values of the equipment, as stored from telemetry.</summary>
public sealed record EquipmentElectricalSnapshot(DateTime CapturedAtUtc, float Voltage, float Current, float PowerFactor,
    float Frequency, float? LeakageCurrentAmps, string? AnomalyType, string? AnomalySeverity,
    float? RelativeHumidityPercent = null, bool? PanelSurfaceMoistureDetected = null, float? TemperatureCelsius = null);

/// <summary>Everything the risk policy needs; no persistence or framework types.</summary>
public sealed record EquipmentRiskInput(bool HasSensor, ThresholdConfig Thresholds, EquipmentElectricalSnapshot? Last,
    int OpenCriticalAlerts, int OpenNonCriticalAlerts);

/// <summary>Stable codes of the risk explanation, so clients can translate it instead of showing the English text.</summary>
public static class RiskReasonCodes
{
    public const string NoSensor = "NO_SENSOR";
    public const string NoTelemetryYet = "NO_TELEMETRY_YET";
    public const string TelemetrySilent = "TELEMETRY_SILENT";
    public const string OpenCriticalAlerts = "OPEN_CRITICAL_ALERTS";
    public const string CriticalAnomaly = "CRITICAL_ANOMALY";
    public const string LeakageAtAlertLimit = "LEAKAGE_AT_ALERT_LIMIT";
    public const string OvercurrentLowPowerFactor = "OVERCURRENT_LOW_POWER_FACTOR";
    public const string PanelMoisture = "PANEL_MOISTURE";
    public const string TemperatureAtMax = "TEMPERATURE_AT_MAX";
    public const string OpenNonCriticalAlerts = "OPEN_NON_CRITICAL_ALERTS";
    public const string AnomalyFlagged = "ANOMALY_FLAGGED";
    public const string LeakageAboveNormal = "LEAKAGE_ABOVE_NORMAL";
    public const string CurrentAboveMax = "CURRENT_ABOVE_MAX";
    public const string VoltageOutOfRange = "VOLTAGE_OUT_OF_RANGE";
    public const string PowerFactorLow = "POWER_FACTOR_LOW";
    public const string HumidityHigh = "HUMIDITY_HIGH";
    public const string TemperatureAboveWarning = "TEMPERATURE_ABOVE_WARNING";
    public const string WithinLimits = "WITHIN_LIMITS";
}

/// <summary>One reason of a risk level: a stable <see cref="Code"/>, its interpolation values and the English message.</summary>
public sealed record RiskReason(string Code, string Message, IReadOnlyDictionary<string, string> Values);

public sealed record EquipmentRiskAssessment(string Level, IReadOnlyList<RiskReason> Details)
{
    /// <summary>The English messages, kept for clients that do not translate by code.</summary>
    public IReadOnlyList<string> Reasons { get; } = Details.Select(d => d.Message).ToArray();
}

/// <summary>
///     Domain service: derives the operational risk of equipment from its sensor state, its configured limits,
///     its last measurement and its unresolved alerts. Rules are evaluated from most to least severe.
/// </summary>
public static class EquipmentRiskPolicy
{
    private static string N(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static RiskReason R(string code, string message, params (string Key, string Value)[] values) =>
        new(code, message, values.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal));

    public static EquipmentRiskAssessment Evaluate(EquipmentRiskInput input, DateTime nowUtc)
    {
        if (!input.HasSensor)
            return new(EquipmentRiskLevel.Unknown, [R(RiskReasonCodes.NoSensor, "No sensor is linked to this equipment.")]);
        if (input.Last == null)
            return new(EquipmentRiskLevel.Unknown, [R(RiskReasonCodes.NoTelemetryYet, "The sensor has not reported telemetry yet.")]);

        var t = input.Thresholds;
        var last = input.Last;
        if (nowUtc - last.CapturedAtUtc > TimeSpan.FromMinutes(t.DisconnectionThresholdMin))
            return new(EquipmentRiskLevel.Disconnected, [R(RiskReasonCodes.TelemetrySilent,
                $"No telemetry for more than {t.DisconnectionThresholdMin} minute(s).",
                ("minutes", t.DisconnectionThresholdMin.ToString(CultureInfo.InvariantCulture)))]);

        var critical = new List<RiskReason>();
        if (input.OpenCriticalAlerts > 0)
            critical.Add(R(RiskReasonCodes.OpenCriticalAlerts, $"{input.OpenCriticalAlerts} open critical alert(s).",
                ("count", input.OpenCriticalAlerts.ToString(CultureInfo.InvariantCulture))));
        if (last.AnomalySeverity == nameof(EAnomalySeverity.Critical))
            critical.Add(R(RiskReasonCodes.CriticalAnomaly, $"Last reading flagged {last.AnomalyType} as critical.",
                ("anomalyType", last.AnomalyType ?? string.Empty)));
        if (last.LeakageCurrentAmps is { } leak && leak >= t.AlertLimitAmps)
            critical.Add(R(RiskReasonCodes.LeakageAtAlertLimit,
                $"Leakage current {leak:0.###} A reaches the alert limit of {t.AlertLimitAmps:0.###} A.",
                ("value", N(leak, "0.###")), ("limit", N(t.AlertLimitAmps, "0.###"))));
        if (last.Current > t.MaxCurrentAmps && last.PowerFactor < 0.7f)
            critical.Add(R(RiskReasonCodes.OvercurrentLowPowerFactor, "Overcurrent with a very low power factor (short-circuit risk)."));
        if (last.PanelSurfaceMoistureDetected == true)
            critical.Add(R(RiskReasonCodes.PanelMoisture, "Moisture detected on the electrical panel surface."));
        if (last.TemperatureCelsius is { } hot && hot >= t.MaxTemperatureCelsius)
            critical.Add(R(RiskReasonCodes.TemperatureAtMax,
                $"Temperature {hot:0.#} °C reaches the max limit of {t.MaxTemperatureCelsius:0.#} °C.",
                ("value", N(hot, "0.#")), ("limit", N(t.MaxTemperatureCelsius, "0.#"))));
        if (critical.Count > 0) return new(EquipmentRiskLevel.CriticalRisk, critical);

        var warnings = new List<RiskReason>();
        if (input.OpenNonCriticalAlerts > 0)
            warnings.Add(R(RiskReasonCodes.OpenNonCriticalAlerts, $"{input.OpenNonCriticalAlerts} open non-critical alert(s).",
                ("count", input.OpenNonCriticalAlerts.ToString(CultureInfo.InvariantCulture))));
        if (last.AnomalyType != null)
            warnings.Add(R(RiskReasonCodes.AnomalyFlagged, $"Last reading flagged {last.AnomalyType}.", ("anomalyType", last.AnomalyType)));
        if (last.LeakageCurrentAmps is { } minor && minor > t.NormalLimitAmps)
            warnings.Add(R(RiskReasonCodes.LeakageAboveNormal,
                $"Leakage current {minor:0.###} A is above the normal limit of {t.NormalLimitAmps:0.###} A.",
                ("value", N(minor, "0.###")), ("limit", N(t.NormalLimitAmps, "0.###"))));
        if (last.Current > t.MaxCurrentAmps)
            warnings.Add(R(RiskReasonCodes.CurrentAboveMax, $"Current {last.Current:0.##} A exceeds {t.MaxCurrentAmps:0.##} A.",
                ("value", N(last.Current, "0.##")), ("limit", N(t.MaxCurrentAmps, "0.##"))));
        if (last.Voltage > t.NominalVoltage * 1.10f || last.Voltage < t.NominalVoltage * 0.90f)
            warnings.Add(R(RiskReasonCodes.VoltageOutOfRange, $"Voltage {last.Voltage:0.#} V is outside ±10% of {t.NominalVoltage:0.#} V.",
                ("value", N(last.Voltage, "0.#")), ("nominal", N(t.NominalVoltage, "0.#"))));
        if (last.PowerFactor < t.MinPowerFactor)
            warnings.Add(R(RiskReasonCodes.PowerFactorLow, $"Power factor {last.PowerFactor:0.##} is below {t.MinPowerFactor:0.##}.",
                ("value", N(last.PowerFactor, "0.##")), ("limit", N(t.MinPowerFactor, "0.##"))));
        if (last.RelativeHumidityPercent is { } humidity && humidity >= MoistureHazardPolicy.WarningRelativeHumidityPercent)
            warnings.Add(R(RiskReasonCodes.HumidityHigh,
                $"Relative humidity {humidity:0.#}% near the panel is at or above {MoistureHazardPolicy.WarningRelativeHumidityPercent:0}%.",
                ("value", N(humidity, "0.#")), ("limit", N(MoistureHazardPolicy.WarningRelativeHumidityPercent, "0"))));
        if (last.TemperatureCelsius is { } warm && warm >= t.WarningTemperatureCelsius && warm < t.MaxTemperatureCelsius)
            warnings.Add(R(RiskReasonCodes.TemperatureAboveWarning,
                $"Temperature {warm:0.#} °C is at or above the warning limit of {t.WarningTemperatureCelsius:0.#} °C.",
                ("value", N(warm, "0.#")), ("limit", N(t.WarningTemperatureCelsius, "0.#"))));
        return warnings.Count > 0
            ? new(EquipmentRiskLevel.Warning, warnings)
            : new(EquipmentRiskLevel.Safe, [R(RiskReasonCodes.WithinLimits, "Operating within configured limits.")]);
    }
}
