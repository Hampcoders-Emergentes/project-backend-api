using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
namespace Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;

/// <summary>
///     A store, area, equipment or store-owned record does not exist or is not visible to the actor (deliberate
///     non-disclosure). <see cref="ErrorCode"/> is STORE_NOT_FOUND when the store itself could not be resolved.
/// </summary>
public sealed class HierarchyNotFoundException(string errorCode = ErrorCodes.ResourceNotFound) : Exception("Resource not found."), ICodedError
{
    public string ErrorCode { get; } = errorCode;
    public static HierarchyNotFoundException Store() => new(ErrorCodes.StoreNotFound);
}
