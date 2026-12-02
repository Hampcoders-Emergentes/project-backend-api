using System.Net;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;

/// <summary>
///     Bound from "N8n". Each event is posted to Routes[event] (absolute URL, or a path relative to BaseUrl), or, when that
///     route is empty, to {BaseUrl}{DefaultPath}. DefaultPath may contain {event}. Route keys may use '_' instead of '.'.
/// </summary>
public sealed class N8nSettings
{
    public const string Section = "N8n";
    public const int MinSecretLength = 16;

    /// <summary>For example https://n8n.example.com or http://n8n.railway.internal:5678 (Railway private network).</summary>
    public string? BaseUrl { get; set; }
    /// <summary>Key of the HMAC-SHA256 signature sent in X-Electrolink-Signature.</summary>
    public string? SigningSecret { get; set; }
    public int TimeoutSeconds { get; set; } = 10;
    /// <summary>Path used for events without their own route: one n8n Webhook node that switches on X-Electrolink-Event.</summary>
    public string DefaultPath { get; set; } = "/webhook/electrolink/events";
    public Dictionary<string, string> Routes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Enabled => !string.IsNullOrWhiteSpace(BaseUrl) || Routes.Values.Any(IsAbsolute);

    /// <summary>The endpoint of an event, or null when the event is not routed anywhere.</summary>
    public Uri? EndpointFor(string eventName)
    {
        var route = Route(eventName);
        if (route != null && IsAbsolute(route)) return new Uri(route);
        if (string.IsNullOrWhiteSpace(BaseUrl)) return null;
        var path = route ?? (string.IsNullOrWhiteSpace(DefaultPath) ? "/webhook/{event}" : DefaultPath).Replace("{event}", eventName, StringComparison.Ordinal);
        return new Uri(BaseUrl.TrimEnd('/') + "/" + path.TrimStart('/'));
    }

    private string? Route(string eventName) =>
        Routes.TryGetValue(eventName, out var r) || Routes.TryGetValue(eventName.Replace('.', '_'), out r)
            ? string.IsNullOrWhiteSpace(r) ? null : r.Trim() : null;

    /// <remarks>Only http(s) URLs count: on Unix a path such as "/webhook/x" also parses as an absolute file:// URI.</remarks>
    private static bool IsAbsolute(string route) =>
        Uri.TryCreate(route, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}

/// <summary>
///     Destinations accepted for n8n webhooks: any https URL, or plain http only inside the Railway private network
///     (*.railway.internal) or to the local machine. Credentials in the URL are rejected.
/// </summary>
public static class N8nEndpointPolicy
{
    public static bool IsAllowed(Uri uri)
    {
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (uri.Scheme == Uri.UriSchemeHttps) return true;
        if (uri.Scheme != Uri.UriSchemeHttp) return false;
        var host = uri.IdnHost;
        return host.EndsWith(".railway.internal", StringComparison.OrdinalIgnoreCase)
               || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
               || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip));
    }

    /// <summary>Configuration problems, empty when the settings are usable (checked at startup).</summary>
    public static IReadOnlyList<string> Validate(N8nSettings settings, IEnumerable<string> events)
    {
        var errors = new List<string>();
        if (!settings.Enabled) return errors;
        if (string.IsNullOrWhiteSpace(settings.SigningSecret) || settings.SigningSecret.Length < N8nSettings.MinSecretLength)
            errors.Add($"N8n:SigningSecret must have at least {N8nSettings.MinSecretLength} characters when n8n is enabled.");
        if (!string.IsNullOrWhiteSpace(settings.BaseUrl) && !Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out _))
            errors.Add("N8n:BaseUrl must be an absolute URL.");
        foreach (var name in events)
        {
            Uri? endpoint;
            try { endpoint = settings.EndpointFor(name); }
            catch (UriFormatException) { errors.Add($"N8n route of {name} is not a valid URL."); continue; }
            if (endpoint != null && !IsAllowed(endpoint))
                errors.Add($"N8n endpoint of {name} must be https, or http inside *.railway.internal / localhost.");
        }
        return errors;
    }
}
