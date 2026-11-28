namespace Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;

/// <summary>
///     The request is valid but the resource's current state does not allow it (e.g. cancelling a plan that is not paid).
///     Answered as 409 with <see cref="ErrorCode"/>. It is an <see cref="InvalidOperationException"/> so existing handlers of
///     invalid transitions keep working.
/// </summary>
public class StateConflictException(string message, string errorCode = ErrorCodes.Conflict) : InvalidOperationException(message), ICodedError
{
    public string ErrorCode { get; } = errorCode;
}

/// <summary>A server-side setting the operation needs is missing (e.g. a payment price). Answered as 503.</summary>
public class ServiceNotConfiguredException(string message) : InvalidOperationException(message), ICodedError
{
    public string ErrorCode => ErrorCodes.ServiceUnavailable;
}

/// <summary>A third-party provider (payments, storage) failed or rejected the call. Answered as 502.</summary>
public class UpstreamServiceException : Exception, ICodedError
{
    public UpstreamServiceException(string message) : base(message) { }
    public UpstreamServiceException(string message, Exception inner) : base(message, inner) { }
    public string ErrorCode => ErrorCodes.UpstreamFailure;
}
