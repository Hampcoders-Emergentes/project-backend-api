using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.IAM.Interfaces.ACL;

/// <summary>The authenticated worker of a request to a worker endpoint.</summary>
public sealed record WorkerIdentity(UserId UserId, string Dni, string FullName, string StoreId);

public static class WorkerContext
{
    /// <summary>The worker behind the request, or null when the caller is not a worker account.</summary>
    public static WorkerIdentity? CurrentWorker(this HttpContext context) =>
        context.Items["User"] is User { Worker: { } w } user ? new WorkerIdentity(user.Id, w.Dni, w.FullName, w.StoreId) : null;
}
