using Npgsql;

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Hosting;

/// <summary>Container-platform conventions (Railway): dynamic PORT and a postgres:// DATABASE_URL.</summary>
public static class PlatformHosting
{
    /// <summary>
    ///     Binds Kestrel to http://0.0.0.0:$PORT when the platform provides PORT. Without it the image default applies
    ///     (ASPNETCORE_HTTP_PORTS=8080), or launchSettings locally.
    /// </summary>
    public static void BindPlatformPort(this WebApplicationBuilder builder)
    {
        var port = Environment.GetEnvironmentVariable("PORT");
        if (int.TryParse(port, out var value) && value is > 0 and < 65536)
            builder.WebHost.UseUrls($"http://0.0.0.0:{value}");
    }

    /// <summary>
    ///     ConnectionStrings:DefaultConnection, or else DATABASE_URL (postgres://user:password@host:port/database) converted to an
    ///     Npgsql connection string. Throws a clear error when neither is set.
    /// </summary>
    public static string ResolveConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var url = configuration["DATABASE_URL"];
        if (!string.IsNullOrWhiteSpace(url)) return FromDatabaseUrl(url);
        throw new InvalidOperationException(
            "No database configured: set ConnectionStrings__DefaultConnection or DATABASE_URL (postgres://user:password@host:port/db).");
    }

    public static string FromDatabaseUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "postgres" && uri.Scheme != "postgresql"))
            throw new InvalidOperationException("DATABASE_URL must be a postgres:// URL.");
        var credentials = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : null,
            // Railway's private network (*.railway.internal) is plain TCP; the public proxy offers TLS.
            SslMode = uri.Host.EndsWith(".railway.internal", StringComparison.OrdinalIgnoreCase) ? SslMode.Disable : SslMode.Prefer
        };
        return builder.ConnectionString;
    }
}
