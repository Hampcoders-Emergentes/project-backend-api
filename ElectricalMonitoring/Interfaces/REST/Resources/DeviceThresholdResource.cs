using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using System.Text.Json.Serialization;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.REST.Resources;

public record DeviceThresholdResource(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("thresholds")] DeviceThresholdValues Thresholds
);

public record DeviceThresholdValues(
    [property: JsonPropertyName("normalLimitAmps")]       float NormalLimitAmps,
    [property: JsonPropertyName("alertLimitAmps")]        float AlertLimitAmps,
    [property: JsonPropertyName("nominalVoltage")]        float NominalVoltage,
    [property: JsonPropertyName("maxConsumptionWatts")]   float MaxConsumptionWatts,
    [property: JsonPropertyName("maxCurrentAmps")]        float MaxCurrentAmps,
    [property: JsonPropertyName("minPowerFactor")]        float MinPowerFactor,
    [property: JsonPropertyName("nominalFrequency")]      float NominalFrequency,
    [property: JsonPropertyName("disconnectionThresholdMin")] int DisconnectionThresholdMin,
    [property: JsonPropertyName("warningTemperatureCelsius")] float WarningTemperatureCelsius,
    [property: JsonPropertyName("maxTemperatureCelsius")] float MaxTemperatureCelsius
);
