using System.Globalization;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.ElectricalMonitoring.Domain;

public sealed class EquipmentRiskReasonCodesTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ThresholdConfig Limits = ThresholdConfig.Default();

    private static EquipmentElectricalSnapshot Snapshot(DateTime? at = null, float current = 5, float powerFactor = 0.95f,
        string? anomaly = null, string? severity = null) =>
        new(at ?? Now.AddSeconds(-2), 220, current, powerFactor, 60, null, anomaly, severity);

    private static EquipmentRiskAssessment Assess(EquipmentElectricalSnapshot? last, bool sensor = true, int critical = 0, int nonCritical = 0) =>
        EquipmentRiskPolicy.Evaluate(new EquipmentRiskInput(sensor, Limits, last, critical, nonCritical), Now);

    [Fact]
    public void Evaluate_WithoutSensor_ReturnsTheNoSensorCode()
    {
        var risk = Assess(null, sensor: false);

        Assert.Equal(EquipmentRiskLevel.Unknown, risk.Level);
        Assert.Equal([RiskReasonCodes.NoSensor], risk.Details.Select(d => d.Code));
    }

    [Fact]
    public void Evaluate_WithSensorButNoReading_ReturnsTheNoTelemetryYetCode()
    {
        var risk = Assess(null);

        Assert.Equal([RiskReasonCodes.NoTelemetryYet], risk.Details.Select(d => d.Code));
    }

    [Fact]
    public void Evaluate_WhenTheSensorWentSilent_CarriesTheThresholdMinutes()
    {
        var risk = Assess(Snapshot(Now.AddMinutes(-30)));

        var reason = Assert.Single(risk.Details);
        Assert.Equal(EquipmentRiskLevel.Disconnected, risk.Level);
        Assert.Equal(RiskReasonCodes.TelemetrySilent, reason.Code);
        Assert.Equal(Limits.DisconnectionThresholdMin.ToString(CultureInfo.InvariantCulture), reason.Values["minutes"]);
    }

    [Fact]
    public void Evaluate_WithOpenCriticalAlerts_ReturnsCriticalRiskWithTheCount()
    {
        var risk = Assess(Snapshot(), critical: 3);

        var reason = Assert.Single(risk.Details);
        Assert.Equal(EquipmentRiskLevel.CriticalRisk, risk.Level);
        Assert.Equal((RiskReasonCodes.OpenCriticalAlerts, "3"), (reason.Code, reason.Values["count"]));
    }

    [Fact]
    public void Evaluate_WhenEverythingIsWithinLimits_ReturnsTheWithinLimitsCode()
    {
        var risk = Assess(Snapshot());

        Assert.Equal(EquipmentRiskLevel.Safe, risk.Level);
        Assert.Equal([RiskReasonCodes.WithinLimits], risk.Details.Select(d => d.Code));
    }

    [Fact]
    public void Evaluate_WithLowPowerFactor_CarriesTheValueAndTheLimit()
    {
        var risk = Assess(Snapshot(powerFactor: 0.6f));

        var reason = Assert.Single(risk.Details);
        Assert.Equal(RiskReasonCodes.PowerFactorLow, reason.Code);
        Assert.Equal(("0.6", "0.85"), (reason.Values["value"], reason.Values["limit"]));
    }

    [Fact]
    public void Evaluate_FormatsTheValuesWithADotWhateverTheServerCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("es-ES");
        try
        {
            var risk = Assess(Snapshot(powerFactor: 0.6f));

            Assert.Equal("0.6", Assert.Single(risk.Details).Values["value"]);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void Evaluate_KeepsTheEnglishMessagesInTheSameOrderAsTheCodes()
    {
        var risk = Assess(Snapshot(current: 30, powerFactor: 0.8f, anomaly: "OVERCURRENT"), nonCritical: 2);

        Assert.Equal(risk.Details.Count, risk.Reasons.Count);
        Assert.Equal(risk.Details.Select(d => d.Message), risk.Reasons);
        Assert.Contains(risk.Details, d => d.Code == RiskReasonCodes.AnomalyFlagged && d.Values["anomalyType"] == "OVERCURRENT");
    }
}
