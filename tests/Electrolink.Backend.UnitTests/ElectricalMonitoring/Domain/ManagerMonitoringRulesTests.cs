using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Notifications.Application;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.ElectricalMonitoring.Domain;

public sealed class ManagerMonitoringRulesTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData(59.9f, null)]
    [InlineData(60f, EAnomalySeverity.Medium)]
    [InlineData(79.9f, EAnomalySeverity.Medium)]
    [InlineData(80f, EAnomalySeverity.Critical)]
    public void Temperature_policy_uses_the_warning_and_max_limits(float? celsius, EAnomalySeverity? expected)
    {
        var finding = EquipmentTemperaturePolicy.Evaluate(celsius, ThresholdConfig.Default());
        Assert.Equal(expected, finding?.Severity);
        if (finding != null) Assert.Equal("HIGH_TEMPERATURE", AlertAnomalyType.FromDetection(finding.Value.Type));
    }

    [Fact]
    public void Temperature_limits_must_be_ordered_and_in_range()
    {
        Assert.Throws<ArgumentException>(() => ThresholdConfig.Create(220, 5000, 20, 0.85f, 60, 10, 0.2f, 0.6f, 90, 90));
        Assert.Throws<ArgumentException>(() => ThresholdConfig.Create(220, 5000, 20, 0.85f, 60, 10, 0.2f, 0.6f, 60, 500));
        Assert.Equal(120f, ThresholdConfig.Create(220, 5000, 20, 0.85f, 60, 10, 0.2f, 0.6f, 90, 120).MaxTemperatureCelsius);
    }

    [Fact]
    public void Rule_occurrences_map_to_one_deterministic_alert()
    {
        var detection = new RuleDetection("connection-lost:binding-1:42", "equipment-1", UserId.From("us-1"), "ConnectionLost", "Medium",
            DateTime.UtcNow, UsesDefaultThresholds: true, FoldIntoActive: false);
        var alert = Alert.OpenFromRule(detection);
        Assert.Equal(Alert.RuleAlertId("connection-lost:binding-1:42"), alert.Id);
        Assert.Equal(("CONNECTION_LOST", "NON_CRITICAL", "TELEMETRY"), (alert.AnomalyType, alert.Severity, alert.Source));
        Assert.True(alert.UsesDefaultThresholds);
        Assert.Null(alert.BindingId);
        Assert.NotEqual(alert.Id, Alert.RuleAlertId("connection-lost:binding-1:43"));
    }

    [Fact]
    public void Incomplete_checklist_submission_stays_a_draft_with_its_missing_fields()
    {
        var first = SafetyChecklistCatalog.Items[0].Code;
        var second = SafetyChecklistCatalog.Items[1].Code;
        var checklist = WeeklySafetyChecklist.Start("store-1", "EMP-1", "Ana", new DateOnly(2026, 11, 30),
            [new ChecklistItem(first, "", "PASS", null), new ChecklistItem(second, "", "FAIL", null)], null, submit: true, "us-1", DateTime.UtcNow);

        Assert.Equal(ChecklistStatus.Draft, checklist.Status);
        Assert.Contains(second + ".notes", checklist.MissingFields);
        Assert.Equal(SafetyChecklistCatalog.Items.Count - 2 + 1, checklist.MissingFields.Count);
    }

    [Theory]
    [InlineData("EMAIL", "manager@example.com", "m***@example.com")]
    [InlineData("SMS", "+51987654321", "********4321")]
    [InlineData("WEBHOOK", "https://hooks.example.com/secret/path", "https://hooks.example.com/…")]
    public void Delivery_destinations_are_masked(string channel, string destination, string expected) =>
        Assert.Equal(expected, AlertDispatcher.Mask(channel, destination));
}
