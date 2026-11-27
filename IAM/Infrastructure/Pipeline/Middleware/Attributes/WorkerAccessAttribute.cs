namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;

/// <summary>
///     Marks an endpoint of the mobile worker app. Worker tokens (role WORKER) are rejected everywhere else, and endpoints
///     with <see cref="WorkersOnly"/> reject manager tokens: web endpoints serve managers, mobile endpoints serve workers.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class WorkerAccessAttribute(bool workersOnly = true) : Attribute
{
    public bool WorkersOnly { get; } = workersOnly;
}
