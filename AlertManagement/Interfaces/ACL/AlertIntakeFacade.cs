using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;

/// <summary>An anomaly detected by Electrical Monitoring on a stored measurement.</summary>
public sealed record AnomalyDetection(string BindingId, string ReadingId, string EquipmentId, UserId OwnerUserId,
    string AnomalyType, string DetectionSeverity, DateTime CapturedAtUtc, DateTime DetectedAtUtc, bool UsesDefaultThresholds = false);

/// <summary>A condition found by a scheduled rule (no triggering reading). See <see cref="IAlertIntakeFacade.StageRule"/>.</summary>
public sealed record RuleAnomaly(string RuleKey, string EquipmentId, UserId OwnerUserId, string AnomalyType, string DetectionSeverity,
    DateTime DetectedAtUtc, bool UsesDefaultThresholds, bool FoldIntoActive);


/// <summary>
///     Public ACL of Alert Management for the telemetry pipeline. <see cref="Stage"/> adds the alert to the caller's unit of
///     work so it commits atomically with the measurement; <see cref="PublishCommitted"/> must be called after the commit.
/// </summary>
public interface IAlertIntakeFacade
{
    Task Stage(AnomalyDetection detection, CancellationToken ct, bool live = true);
    /// <summary>
    ///     Stages the alert of a scheduled-rule occurrence in the caller's unit of work. One occurrence (rule key) opens at most
    ///     one alert, and an equipment never gets a second active alert of the same type. Returns true when an alert was staged.
    /// </summary>
    Task<bool> StageRule(RuleAnomaly anomaly, CancellationToken ct) => Task.FromResult(false);
    Task PublishCommitted(CancellationToken ct);
}

public sealed class AlertIntakeFacade(AlertMaterializer materializer) : IAlertIntakeFacade
{
    public Task Stage(AnomalyDetection d, CancellationToken ct, bool live = true) =>
        materializer.Stage(new DetectedMeasurement(d.BindingId, d.ReadingId, d.EquipmentId, d.OwnerUserId, d.AnomalyType,
            d.DetectionSeverity, d.CapturedAtUtc, d.DetectedAtUtc, d.UsesDefaultThresholds), ct, live);

    public Task<bool> StageRule(RuleAnomaly a, CancellationToken ct) =>
        materializer.StageRule(new RuleDetection(a.RuleKey, a.EquipmentId, a.OwnerUserId, a.AnomalyType, a.DetectionSeverity,
            a.DetectedAtUtc, a.UsesDefaultThresholds, a.FoldIntoActive), ct);

    public Task PublishCommitted(CancellationToken ct) => materializer.PublishCommitted(ct);
}
