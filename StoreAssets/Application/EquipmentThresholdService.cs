using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Repositories;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.StoreAssets.Application;

/// <param name="WarningTemperatureCelsius">Equipment temperature that raises a non-critical HIGH_TEMPERATURE alert.</param>
/// <param name="MaxTemperatureCelsius">Equipment temperature that raises a critical HIGH_TEMPERATURE alert.</param>
/// <param name="IsDefault">True while the equipment still uses the system defaults (no manager has saved thresholds).</param>
/// <param name="CustomizedAtUtc">When a manager last saved the thresholds; null while defaults apply.</param>
public sealed record EquipmentThresholdsResource(float NominalVoltage, float MaxConsumptionWatts, float MaxCurrentAmps,
    float MinPowerFactor, float NominalFrequency, int DisconnectionThresholdMin, float NormalLimitAmps, float AlertLimitAmps,
    float WarningTemperatureCelsius, float MaxTemperatureCelsius, bool IsDefault, DateTime? CustomizedAtUtc);

/// <param name="WarningTemperatureCelsius">Optional; the current value is kept when omitted.</param>
/// <param name="MaxTemperatureCelsius">Optional; the current value is kept when omitted.</param>
public sealed record EquipmentThresholdsInput(float NominalVoltage, float MaxConsumptionWatts, float MaxCurrentAmps,
    float MinPowerFactor, float NominalFrequency, int DisconnectionThresholdMin, float NormalLimitAmps, float AlertLimitAmps,
    float? WarningTemperatureCelsius = null, float? MaxTemperatureCelsius = null);

public sealed record GetEquipmentThresholdsQuery(UserId Actor, string StoreId, string AreaId, string EquipmentId);
public sealed record UpdateEquipmentThresholdsCommand(UserId Actor, string StoreId, string AreaId, string EquipmentId,
    EquipmentThresholdsInput Thresholds);

/// <summary>View and change the operating limits of one piece of equipment owned by the actor.</summary>
public sealed class EquipmentThresholdService(StoreHierarchyService hierarchy, IStoreHierarchyRepository repository,
    IAuditTrail? audit = null)
{
    public async Task<EquipmentThresholdsResource> Handle(GetEquipmentThresholdsQuery query, CancellationToken ct)
    {
        await hierarchy.GetEquipment(query.Actor, query.StoreId, query.AreaId, query.EquipmentId, ct);
        var equipment = await repository.FindEquipmentAsync(query.Actor, query.StoreId, query.AreaId, query.EquipmentId, ct)
            ?? throw new HierarchyNotFoundException();
        return Resource(equipment);
    }

    public async Task<EquipmentThresholdsResource> Handle(UpdateEquipmentThresholdsCommand command, CancellationToken ct)
    {
        await hierarchy.GetEquipment(command.Actor, command.StoreId, command.AreaId, command.EquipmentId, ct);
        var equipment = await repository.FindEquipmentAsync(command.Actor, command.StoreId, command.AreaId, command.EquipmentId, ct)
            ?? throw new HierarchyNotFoundException();
        var t = command.Thresholds;
        var current = equipment.Thresholds;
        equipment.UpdateThresholds(ThresholdConfig.Create(t.NominalVoltage, t.MaxConsumptionWatts, t.MaxCurrentAmps,
            t.MinPowerFactor, t.NominalFrequency, t.DisconnectionThresholdMin, t.NormalLimitAmps, t.AlertLimitAmps,
            t.WarningTemperatureCelsius ?? current.WarningTemperatureCelsius, t.MaxTemperatureCelsius ?? current.MaxTemperatureCelsius),
            DateTime.UtcNow);
        repository.Update(equipment);
        await repository.SaveAsync(ct);
        RecordChange(command.StoreId, equipment, current);
        return Resource(equipment);
    }

    private static readonly IReadOnlyDictionary<string, (string Label, string Unit)> Labels = new Dictionary<string, (string, string)>
    {
        ["normalLimitAmps"] = ("leakage normal", "A"), ["alertLimitAmps"] = ("leakage max", "A"),
        ["nominalVoltage"] = ("nominal voltage", "V"), ["maxConsumptionWatts"] = ("max consumption", "W"),
        ["maxCurrentAmps"] = ("max current", "A"), ["minPowerFactor"] = ("min power factor", ""),
        ["nominalFrequency"] = ("nominal frequency", "Hz"), ["disconnectionThresholdMin"] = ("disconnection", " min"),
        ["warningTemperatureCelsius"] = ("warning temperature", "°C"), ["maxTemperatureCelsius"] = ("max temperature", "°C"),
    };

    private void RecordChange(string storeId, Domain.Model.ElectricalEquipment equipment, ThresholdConfig before)
    {
        if (audit == null) return;
        var after = equipment.Thresholds;
        var changes = new AuditChangeSet()
            .Add("normalLimitAmps", before.NormalLimitAmps, after.NormalLimitAmps)
            .Add("alertLimitAmps", before.AlertLimitAmps, after.AlertLimitAmps)
            .Add("nominalVoltage", before.NominalVoltage, after.NominalVoltage)
            .Add("maxConsumptionWatts", before.MaxConsumptionWatts, after.MaxConsumptionWatts)
            .Add("maxCurrentAmps", before.MaxCurrentAmps, after.MaxCurrentAmps)
            .Add("minPowerFactor", before.MinPowerFactor, after.MinPowerFactor)
            .Add("nominalFrequency", before.NominalFrequency, after.NominalFrequency)
            .Add("disconnectionThresholdMin", before.DisconnectionThresholdMin, after.DisconnectionThresholdMin)
            .Add("warningTemperatureCelsius", before.WarningTemperatureCelsius, after.WarningTemperatureCelsius)
            .Add("maxTemperatureCelsius", before.MaxTemperatureCelsius, after.MaxTemperatureCelsius);
        var summary = changes.Count == 0
            ? $"Thresholds saved on {equipment.Name} (no value changed)"
            : $"Thresholds updated on {equipment.Name} ({changes.Describe(Labels)})";
        audit.Record(new AuditEvent(AuditEventTypes.ThresholdUpdated, AuditCategories.Configuration, summary, "Equipment", equipment.Id,
            equipment.Name, changes.ToDictionaryOrNull(), storeId));
    }

    private static EquipmentThresholdsResource Resource(Domain.Model.ElectricalEquipment e)
    {
        var t = e.Thresholds;
        return new(t.NominalVoltage, t.MaxConsumptionWatts, t.MaxCurrentAmps, t.MinPowerFactor, t.NominalFrequency,
            t.DisconnectionThresholdMin, t.NormalLimitAmps, t.AlertLimitAmps, t.WarningTemperatureCelsius, t.MaxTemperatureCelsius,
            e.UsesDefaultThresholds, e.ThresholdsCustomizedAtUtc);
    }
}
