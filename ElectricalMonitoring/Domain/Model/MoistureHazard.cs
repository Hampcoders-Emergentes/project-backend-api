using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;

/// <summary>
///     Domain service: moisture near distribution boards. Water on the panel surface is critical (shock and short-circuit
///     risk); sustained relative humidity above the safe range is a warning (condensation, corrosion, tracking).
/// </summary>
public static class MoistureHazardPolicy
{
    public const string AnomalyType = AnomalyTypes.MoistureHazard;
    /// <summary>Relative humidity from which the environment of an electrical panel is no longer considered safe.</summary>
    public const float WarningRelativeHumidityPercent = 80f;
    /// <summary>Relative humidity from which condensation on live parts is likely.</summary>
    public const float SevereRelativeHumidityPercent = 90f;

    public static (string Type, EAnomalySeverity Severity)? Evaluate(float? relativeHumidityPercent, bool? panelSurfaceMoistureDetected)
    {
        if (panelSurfaceMoistureDetected == true) return (AnomalyType, EAnomalySeverity.Critical);
        return relativeHumidityPercent switch
        {
            >= SevereRelativeHumidityPercent => (AnomalyType, EAnomalySeverity.High),
            >= WarningRelativeHumidityPercent => (AnomalyType, EAnomalySeverity.Medium),
            _ => null
        };
    }

    /// <summary>Keeps the more severe of two findings (the first wins ties).</summary>
    public static (string Type, EAnomalySeverity Severity)? MostSevere((string Type, EAnomalySeverity Severity)? first,
        (string Type, EAnomalySeverity Severity)? second)
    {
        if (first == null) return second;
        if (second == null || second.Value.Severity <= first.Value.Severity) return first;
        return second;
    }

    /// <summary>Keeps the most severe of the electrical and moisture findings (electrical wins ties).</summary>
    public static (string Type, EAnomalySeverity Severity)? MostSevere((EAnomalyType type, EAnomalySeverity severity)? electrical,
        (string Type, EAnomalySeverity Severity)? moisture)
    {
        if (electrical == null) return moisture;
        if (moisture == null || moisture.Value.Severity <= electrical.Value.severity) return (AnomalyTypes.Normalize(electrical.Value.type.ToString()), electrical.Value.severity);
        return moisture;
    }
}

/// <summary>
///     Domain service: equipment overheating. At or above the equipment's max temperature the reading is critical (fire
///     risk); at or above the warning temperature it is a non-critical warning. Readings without temperature are ignored.
/// </summary>
public static class EquipmentTemperaturePolicy
{
    public const string AnomalyType = AnomalyTypes.HighTemperature;

    public static (string Type, EAnomalySeverity Severity)? Evaluate(float? temperatureCelsius, ThresholdConfig thresholds) =>
        temperatureCelsius switch
        {
            null => null,
            { } t when t >= thresholds.MaxTemperatureCelsius => (AnomalyType, EAnomalySeverity.Critical),
            { } t when t >= thresholds.WarningTemperatureCelsius => (AnomalyType, EAnomalySeverity.Medium),
            _ => null
        };
}
