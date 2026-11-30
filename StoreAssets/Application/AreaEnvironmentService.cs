using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.StoreAssets.Application;

public sealed record GetAreaEnvironmentQuery(UserId Actor, string StoreId, string AreaId);

/// <summary>Environmental reading of one sensor of the area.</summary>
/// <param name="Status">HAZARD, WARNING, NORMAL or UNMONITORED.</param>
/// <param name="Reason">Why the status was chosen, in plain words.</param>
public sealed record EquipmentEnvironmentResource(string EquipmentId, string Name, string Status, float? RelativeHumidityPercent,
    bool? PanelSurfaceMoistureDetected, DateTime? CapturedAtUtc, string Reason);

/// <summary>Ambient humidity and surface moisture near the electrical panels of an area.</summary>
/// <param name="Status">HAZARD (wet surface or humidity at or above <paramref name="SevereHumidityPercent"/>), WARNING (humidity at or
/// above <paramref name="WarningHumidityPercent"/>), NORMAL, or UNMONITORED when no sensor of the area reports environmental data.</param>
/// <param name="IsMonitored">False when the state is unknown: the app must advise caution.</param>
/// <param name="AvoidElectricalContact">True on HAZARD: wet surface warning, avoid connections and switches.</param>
public sealed record AreaEnvironmentResource(string StoreId, string AreaId, string AreaName, string Status, bool IsMonitored,
    bool AvoidElectricalContact, float? MaxRelativeHumidityPercent, bool SurfaceMoistureDetected, string Recommendation,
    float WarningHumidityPercent, float SevereHumidityPercent, IReadOnlyList<EquipmentEnvironmentResource> Sensors, DateTime EvaluatedAtUtc);

/// <summary>Environmental (moisture) supervision of an area for the kitchen staff.</summary>
public sealed class AreaEnvironmentService(StoreHierarchyService hierarchy, IEquipmentLiveStatusFacade liveStatus)
{
    public const string Hazard = "HAZARD";
    public const string Warning = "WARNING";
    public const string Normal = "NORMAL";
    public const string Unmonitored = "UNMONITORED";

    public async Task<AreaEnvironmentResource> Handle(GetAreaEnvironmentQuery query, CancellationToken ct)
    {
        var area = await hierarchy.GetArea(query.Actor, query.StoreId, query.AreaId, ct);
        var rows = (await liveStatus.StoreStatus(query.Actor, query.StoreId, ct)).Equipment.Where(e => e.AreaId == area.Id)
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.EquipmentId, StringComparer.Ordinal).ToList();
        var sensors = rows.Select(Assess).ToList();
        var monitored = sensors.Where(s => s.Status != Unmonitored).ToList();
        var status = monitored.Count == 0 ? Unmonitored
            : monitored.Any(s => s.Status == Hazard) ? Hazard
            : monitored.Any(s => s.Status == Warning) ? Warning
            : Normal;
        var surface = monitored.Any(s => s.PanelSurfaceMoistureDetected == true);
        var maxHumidity = monitored.Where(s => s.RelativeHumidityPercent != null).Select(s => s.RelativeHumidityPercent).DefaultIfEmpty(null).Max();
        return new(query.StoreId, area.Id, area.Name, status, status != Unmonitored, status == Hazard, maxHumidity, surface, Recommendation(status),
            MoistureHazardPolicy.WarningRelativeHumidityPercent, MoistureHazardPolicy.SevereRelativeHumidityPercent, sensors, DateTime.UtcNow);
    }

    private static EquipmentEnvironmentResource Assess(EquipmentLiveStatus e)
    {
        var last = e.Last;
        if (!e.HasSensor) return new(e.EquipmentId, e.Name, Unmonitored, null, null, null, "No sensor is linked to this equipment.");
        if (e.OperationalState is not ("NORMAL" or "ANOMALY") || last == null)
            return new(e.EquipmentId, e.Name, Unmonitored, last?.RelativeHumidityPercent, last?.PanelSurfaceMoistureDetected, last?.CapturedAtUtc,
                "The sensor has not reported recently.");
        if (last.RelativeHumidityPercent == null && last.PanelSurfaceMoistureDetected == null)
            return new(e.EquipmentId, e.Name, Unmonitored, null, null, last.CapturedAtUtc, "The sensor does not measure humidity or surface moisture.");
        var (status, reason) = last switch
        {
            { PanelSurfaceMoistureDetected: true } => (Hazard, "Water detected on the panel surface."),
            { RelativeHumidityPercent: >= MoistureHazardPolicy.SevereRelativeHumidityPercent } =>
                (Hazard, $"Humidity {last.RelativeHumidityPercent:0.#}% is at or above {MoistureHazardPolicy.SevereRelativeHumidityPercent:0}%."),
            { RelativeHumidityPercent: >= MoistureHazardPolicy.WarningRelativeHumidityPercent } =>
                (Warning, $"Humidity {last.RelativeHumidityPercent:0.#}% is at or above {MoistureHazardPolicy.WarningRelativeHumidityPercent:0}%."),
            _ => (Normal, "Humidity and surface moisture are within limits.")
        };
        return new(e.EquipmentId, e.Name, status, last.RelativeHumidityPercent, last.PanelSurfaceMoistureDetected, last.CapturedAtUtc, reason);
    }

    private static string Recommendation(string status) => status switch
    {
        Hazard => "Wet surface warning: do not touch panels, plugs or switches in this area and notify the Manager.",
        Warning => "High humidity near the panels: keep hands and tools dry and avoid unnecessary connections.",
        Normal => "Environmental conditions near the panels are normal.",
        _ => "The environment of this area is not supervised. Proceed with caution near electrical panels."
    };
}
