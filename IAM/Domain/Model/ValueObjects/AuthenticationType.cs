namespace Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;

/// <summary>How a session was authenticated; carried in the access token as the "auth_type" claim.</summary>
public enum AuthenticationType
{
    /// <summary>Manager (web): email and password.</summary>
    Password,
    /// <summary>Worker (mobile): DNI and 4-digit PIN.</summary>
    Pin
}

public static class AuthenticationTypes
{
    public const string ClaimType = "auth_type";
    public static string ClaimValue(AuthenticationType type) => type == AuthenticationType.Pin ? "PIN" : "PASSWORD";
}
