using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.StoreAssets.Application;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.StoreAssets.Interfaces.REST;

/// <summary>Operational risk of one equipment as shown to kitchen staff.</summary>
/// <param name="RiskLevel">SAFE, WARNING, CRITICAL_RISK, DISCONNECTED or UNKNOWN (same vocabulary as the manager views).</param>
/// <param name="OperationalState">NORMAL, ANOMALY or UNKNOWN. UNKNOWN covers no sensor, no telemetry yet and stale telemetry.</param>
/// <param name="IsSupervised">False when the state comes from no sensor or from stale/missing telemetry.</param>
/// <param name="DoNotOperate">True when the risk is CRITICAL_RISK: the app must show the do-not-operate warning.</param>
public sealed record WorkerEquipmentRiskResource(string EquipmentId, string Name, string AreaId, string AreaName, string RiskLevel,
    string OperationalState, bool IsSupervised, bool DoNotOperate, string Recommendation, IReadOnlyList<string> Reasons,
    int OpenCriticalAlerts, int OpenNonCriticalAlerts, ElectricalReadingResource? LastReading, DateTime EvaluatedAtUtc);

/// <summary>Shutdown protocol for the mobile app.</summary>
/// <param name="IsDefault">True when the equipment has no protocol of its own. Then <paramref name="ShutdownSteps"/> carries
/// the "do not manipulate the unit" instructions and <paramref name="NotifyManager"/> is true.</param>
/// <param name="Instruction">Headline to show above the steps.</param>
public sealed record WorkerShutdownProtocolResource(string EquipmentId, string Name, string AreaId, bool IsDefault, bool NotifyManager,
    string Instruction, IReadOnlyList<string> ShutdownSteps, IReadOnlyList<string> EmergencyIsolationSteps, DateTime? UpdatedAtUtc);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkerPanelPauseResource([Range(15, 300)] int DurationSeconds = 60, [StringLength(100)] string? PanelId = null);

/// <summary>
///     Kitchen safety for the mobile worker app: equipment risk, area safe-to-clean status, shutdown protocols
///     and their emergency isolation steps, the electrical incident guide and the touchscreen panel pause. The store always comes from the
///     worker token; ids of another store answer 404. Store reads are authorized as the store's owner, exactly like the
///     manager endpoints, so the same rules apply.
/// </summary>
[ApiController, HumanAuthorize, WorkerAccess]
[Route("api/v1/workers/me")]
[Produces("application/json")]
public sealed class WorkerSafetyController(IStoreAccessFacade stores, IEquipmentLiveStatusFacade liveStatus, KitchenSafetyService safety,
    PanelPauseService pauses, AreaEnvironmentService environment) : ControllerBase
{
    /// <summary>
    ///     Ambient humidity and panel surface moisture of one area: HAZARD (wet surface, avoid electrical contact), WARNING,
    ///     NORMAL, or UNMONITORED when no sensor of the area reports environmental data (advise caution).
    /// </summary>
    [HttpGet("areas/{areaId}/environment")]
    public Task<ActionResult<AreaEnvironmentResource>> Environment(string areaId) =>
        Run(ctx => environment.Handle(new GetAreaEnvironmentQuery(ctx.Owner, ctx.StoreId, areaId), Ct));

    /// <summary>Risk level, supervision state and do-not-operate flag of one equipment of the worker's store.</summary>
    [HttpGet("equipment/{equipmentId}/risk-level")]
    public Task<ActionResult<WorkerEquipmentRiskResource>> RiskLevel(string equipmentId) => Run(async ctx =>
    {
        var equipment = await stores.RequireEquipmentInStore(ctx.Owner, ctx.StoreId, equipmentId, Ct);
        var live = (await liveStatus.StoreStatus(ctx.Owner, ctx.StoreId, Ct)).Equipment.SingleOrDefault(e => e.EquipmentId == equipment.EquipmentId);
        return WorkerRisk.Resource(equipment, live, DateTime.UtcNow);
    });

    /// <summary>SAFE, UNSAFE or UNVERIFIED for the whole area, with the reasons and the per-equipment detail.</summary>
    [HttpGet("areas/{areaId}/safety-status")]
    public Task<ActionResult<AreaSafetyStatusResource>> AreaSafety(string areaId) =>
        Run(ctx => safety.Handle(new GetAreaSafetyStatusQuery(ctx.Owner, ctx.StoreId, areaId), Ct));

    /// <summary>The equipment's own steps, or (isDefault=true) the instruction not to manipulate the unit.</summary>
    [HttpGet("equipment/{equipmentId}/shutdown-protocol")]
    public Task<ActionResult<WorkerShutdownProtocolResource>> ShutdownProtocol(string equipmentId) => Run(async ctx =>
    {
        var equipment = await stores.RequireEquipmentInStore(ctx.Owner, ctx.StoreId, equipmentId, Ct);
        var protocol = await safety.Handle(new GetShutdownProtocolQuery(ctx.Owner, ctx.StoreId, equipment.AreaId, equipment.EquipmentId), Ct);
        return protocol.IsDefault
            ? new WorkerShutdownProtocolResource(protocol.EquipmentId, protocol.Name, equipment.AreaId, true, true,
                EquipmentProtocol.NoProtocolInstruction, EquipmentProtocol.DoNotManipulateSteps, protocol.EmergencyIsolationSteps, null)
            : new WorkerShutdownProtocolResource(protocol.EquipmentId, protocol.Name, equipment.AreaId, false, false,
                "Follow these steps in order to isolate the equipment safely.", protocol.ShutdownSteps, protocol.EmergencyIsolationSteps,
                protocol.UpdatedAtUtc);
    });

    /// <summary>The store's electrical incident guide. Cacheable for offline use.</summary>
    [HttpGet("safety-guides/electrical-incident")]
    [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Client)]
    public Task<ActionResult<ElectricalIncidentGuideResource>> IncidentGuide() =>
        Run(ctx => safety.Handle(new GetElectricalIncidentGuideQuery(ctx.Owner, ctx.StoreId), Ct));

    /// <summary>Locks the store panel's touch input for 15–300 s. 409 ACTIVE_CRITICAL_ALERTS while a critical alert is active.</summary>
    [HttpPost("panel-pause")]
    public Task<ActionResult<PanelPauseResource>> StartPause(WorkerPanelPauseResource? body) =>
        Run(ctx => pauses.Handle(new StartPanelPauseCommand(ctx.Owner, ctx.StoreId, body?.DurationSeconds ?? 60, body?.PanelId, ctx.Worker), Ct));

    [HttpGet("panel-pause")]
    public Task<ActionResult<PanelPauseResource>> GetPause() =>
        Run(ctx => pauses.Handle(new GetPanelPauseQuery(ctx.Owner, ctx.StoreId), Ct));

    /// <summary>Ends the pause early; 200 with the resulting state (same contract as the manager endpoint).</summary>
    [HttpDelete("panel-pause")]
    public Task<ActionResult<PanelPauseResource>> EndPause() =>
        Run(ctx => pauses.Handle(new EndPanelPauseCommand(ctx.Owner, ctx.StoreId), Ct));

    private CancellationToken Ct => HttpContext.RequestAborted;

    private async Task<ActionResult<T>> Run<T>(Func<(string StoreId, UserId Owner, UserId Worker), Task<T>> action)
    {
        if (HttpContext.CurrentWorker() is not { } worker) return Unauthorized();
        var owner = await stores.OwnerOf(worker.StoreId, Ct);
        if (owner == null) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        try { return Ok(await action((worker.StoreId, owner, worker.UserId))); }
        catch (HierarchyNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.ResourceNotFound)); }
        catch (PanelPauseRejectedException e) { return Conflict(ErrorBodies.Coded(e.Message, ErrorCodes.ActiveCriticalAlerts)); }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }
}

/// <summary>Worker-facing reading of the live equipment risk.</summary>
public static class WorkerRisk
{
    public static WorkerEquipmentRiskResource Resource(EquipmentSnapshot equipment, EquipmentLiveStatus? live, DateTime now)
    {
        var risk = live?.RiskLevel ?? EquipmentRiskLevel.Unknown;
        var state = live?.OperationalState switch { "NORMAL" => "NORMAL", "ANOMALY" => "ANOMALY", _ => "UNKNOWN" };
        var supervised = state != "UNKNOWN";
        var doNotOperate = risk == EquipmentRiskLevel.CriticalRisk;
        return new(equipment.EquipmentId, equipment.Name, equipment.AreaId, equipment.AreaName, risk, state, supervised, doNotOperate,
            Recommendation(risk, supervised), live?.RiskReasons ?? ["No sensor is linked to this equipment."],
            live?.OpenCriticalAlerts ?? 0, live?.OpenNonCriticalAlerts ?? 0, live?.LastReading, now);
    }

    public static string Recommendation(string risk, bool supervised) =>
        risk == EquipmentRiskLevel.CriticalRisk ? "Do not operate this equipment. Keep away and notify the Manager."
        : !supervised ? "This equipment is not supervised (no recent sensor signal). Notify the Manager before relying on it."
        : risk == EquipmentRiskLevel.Warning ? "Operate with caution and report anything unusual."
        : "The equipment can be operated normally.";
}
