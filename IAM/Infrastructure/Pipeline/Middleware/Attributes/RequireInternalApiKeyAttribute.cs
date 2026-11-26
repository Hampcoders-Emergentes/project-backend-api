namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;

/// <summary>
///     Service-to-service endpoint authenticated only by the <c>X-Internal-Key</c> header, compared with
///     <c>InternalApi:Key</c>. An empty configured key disables the endpoint (fail closed).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireInternalApiKeyAttribute : Attribute
{
    public const string HeaderName = "X-Internal-Key";
    public const string ConfigurationKey = "InternalApi:Key";
}
