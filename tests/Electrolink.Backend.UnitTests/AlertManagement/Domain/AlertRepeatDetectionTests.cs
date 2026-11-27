using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.AlertManagement.Domain;

public sealed class AlertRepeatDetectionTests
{
    private static readonly DateTime T0 = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly UserId Owner = UserId.From("us-owner");

    private static Alert Critical(DateTime capturedAt) => Alert.Open(new DetectedMeasurement("bind-1", $"r-{capturedAt.Ticks}", "equipment-1",
        Owner, "CurrentLeakage", "Critical", capturedAt, capturedAt));

    [Fact]
    public void Acknowledged_alerts_are_still_active_until_resolved()
    {
        Assert.Equal(["OPEN", "ACKNOWLEDGED", "ASSIGNED"], AlertStatus.Active);

        var alert = Critical(T0);
        alert.Acknowledge(Owner, T0.AddSeconds(5));
        Assert.Equal(AlertStatus.Acknowledged, alert.Status);
        Assert.True(alert.IsActive);

        alert.Resolve(Owner, null, T0.AddSeconds(10));
        Assert.False(alert.IsActive);
    }

    [Fact]
    public void Repeat_detection_counts_and_moves_last_seen_forward_only()
    {
        var alert = Critical(T0);
        Assert.Equal((0, null, T0), (alert.RepeatCount, alert.LastDetectedAtUtc, alert.LastSeenAtUtc));

        alert.RegisterRepeatDetection(T0.AddSeconds(8));
        alert.RegisterRepeatDetection(T0.AddSeconds(16));
        alert.RegisterRepeatDetection(T0.AddSeconds(4)); // replayed, older

        Assert.Equal(3, alert.RepeatCount);
        Assert.Equal(T0.AddSeconds(16), alert.LastDetectedAtUtc);
        Assert.Equal(T0.AddSeconds(16), alert.LastSeenAtUtc);
    }

    [Fact]
    public void Resolved_or_manual_alerts_do_not_absorb_detections()
    {
        var resolved = Critical(T0);
        resolved.Resolve(Owner, null, T0.AddSeconds(1));
        Assert.Throws<AlertStateException>(() => resolved.RegisterRepeatDetection(T0.AddSeconds(8)));

        var manual = Alert.ReportManually("equipment-1", Owner, "SMOKE", "Smoke from the panel", null, T0);
        Assert.Throws<AlertStateException>(() => manual.RegisterRepeatDetection(T0.AddSeconds(8)));
    }
}
