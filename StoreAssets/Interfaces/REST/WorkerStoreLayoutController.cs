using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.StoreAssets.Application;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.StoreAssets.Interfaces.REST;

public sealed record WorkerEquipmentItemResource(string EquipmentId, string Name);
public sealed record WorkerAreaResource(string AreaId, string Name, IReadOnlyList<WorkerEquipmentItemResource> Equipment);
/// <summary>Areas of the worker's store, each with its equipment (empty areas included), ordered by name.</summary>
public sealed record WorkerStoreLayoutResource(string StoreId, string StoreName, IReadOnlyList<WorkerAreaResource> Areas);
/// <param name="RiskLevel">US08: SAFE, WARNING, CRITICAL_RISK, DISCONNECTED or UNKNOWN.</param>
/// <param name="OperationalState">US08: NORMAL, ANOMALY or UNKNOWN (no sensor, no telemetry yet or stale telemetry).</param>
/// <param name="DoNotOperate">True when RiskLevel is CRITICAL_RISK.</param>
public sealed record WorkerEquipmentResource(string EquipmentId, string Name, string AreaId, string AreaName, string RiskLevel = "UNKNOWN",
    string OperationalState = "UNKNOWN", bool IsSupervised = false, bool DoNotOperate = false, string? Recommendation = null);
/// <summary>Every equipment of the worker's store with its area, ordered by area name then equipment name.</summary>
public sealed record WorkerEquipmentListResource(string StoreId, string StoreName, IReadOnlyList<WorkerEquipmentResource> Items);

/// <summary>
///     Read-only layout of the signed-in worker's store: the areaId/equipmentId pairs the mobile app needs for
///     POST /api/v1/workers/me/anomaly-reports. The store always comes from the worker token, never from the client.
/// </summary>
[ApiController, HumanAuthorize, WorkerAccess]
[Route("api/v1/workers/me")]
[Produces("application/json")]
public sealed class WorkerStoreLayoutController(StoreHierarchyService hierarchy, IStoreAccessFacade stores,
    ElectricalMonitoring.Interfaces.ACL.IEquipmentLiveStatusFacade liveStatus) : ControllerBase
{
    private const int AreaPageSize = 100;

    [HttpGet("areas")]
    public async Task<ActionResult<WorkerStoreLayoutResource>> Areas()
    {
        if (await Context() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        var ct = HttpContext.RequestAborted;
        var areas = new List<AreaResource>();
        for (var page = 1; ; page++)
        {
            var batch = await hierarchy.ListAreas(ctx.Owner, ctx.StoreId, page, AreaPageSize, ct);
            areas.AddRange(batch.Items);
            if (!batch.HasMore) break;
        }
        var equipment = (await stores.ListEquipment(ctx.Owner, ctx.StoreId, ct)).ToLookup(e => e.AreaId);
        return Ok(new WorkerStoreLayoutResource(ctx.StoreId, ctx.StoreName, areas
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Id, StringComparer.Ordinal)
            .Select(a => new WorkerAreaResource(a.Id, a.Name, equipment[a.Id]
                .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.EquipmentId, StringComparer.Ordinal)
                .Select(e => new WorkerEquipmentItemResource(e.EquipmentId, e.Name)).ToList()))
            .ToList()));
    }

    [HttpGet("equipment")]
    public async Task<ActionResult<WorkerEquipmentListResource>> Equipment()
    {
        if (await Context() is not { } ctx) return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound));
        var live = (await liveStatus.StoreStatus(ctx.Owner, ctx.StoreId, HttpContext.RequestAborted)).Equipment
            .ToDictionary(e => e.EquipmentId, StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        var items = (await stores.ListEquipment(ctx.Owner, ctx.StoreId, HttpContext.RequestAborted))
            .OrderBy(e => e.AreaName, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.EquipmentId, StringComparer.Ordinal)
            .Select(e =>
            {
                var risk = WorkerRisk.Resource(e, live.GetValueOrDefault(e.EquipmentId), now);
                return new WorkerEquipmentResource(e.EquipmentId, e.Name, e.AreaId, e.AreaName, risk.RiskLevel, risk.OperationalState,
                    risk.IsSupervised, risk.DoNotOperate, risk.Recommendation);
            }).ToList();
        return Ok(new WorkerEquipmentListResource(ctx.StoreId, ctx.StoreName, items));
    }

    /// <summary>The worker's store and its owner (store reads are authorized as the owning manager).</summary>
    private async Task<(string StoreId, string StoreName, UserId Owner)?> Context()
    {
        if (HttpContext.CurrentWorker() is not { } worker) return null;
        var owner = await stores.OwnerOf(worker.StoreId, HttpContext.RequestAborted);
        if (owner == null) return null;
        var name = await stores.StoreName(worker.StoreId, HttpContext.RequestAborted) ?? worker.StoreId;
        return (worker.StoreId, name, owner);
    }
}
