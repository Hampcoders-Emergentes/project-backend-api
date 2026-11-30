using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
namespace Hampcoders.Electrolink.API.AlertManagement.Infrastructure;

/// <summary>Anti-corruption adapter: reads the store's shift roster through the StoreManagement ACL.</summary>
public sealed class OnDutyWorkerAdapter(IStaffRosterFacade roster, IAM.Interfaces.ACL.IIamContextFacade iam) : IOnDutyWorkerPort
{
    public async Task<WorkerAttribution?> OfShift(string storeId, string shiftId, CancellationToken ct)
    {
        var worker = await roster.OfShift(storeId, shiftId, ct);
        return worker == null ? null : new WorkerAttribution(worker.WorkerCode, worker.WorkerName);
    }

    public async Task<WorkerAttribution?> OfWorkerAccount(string storeId, string workerId, CancellationToken ct) =>
        await iam.StoreWorker(storeId, workerId) is { } w ? new WorkerAttribution(w.Dni, w.FullName) : null;

    public async Task<WorkerAttribution?> OnDutyAt(string storeId, DateTime atUtc, CancellationToken ct)
    {
        var worker = await roster.OnDutyAt(storeId, atUtc, ct);
        return worker == null ? null : new WorkerAttribution(worker.WorkerCode, worker.WorkerName);
    }
}
