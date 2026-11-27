using Hampcoders.Electrolink.API.Shared.Infrastructure.Hosting;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Electrolink.Backend.UnitTests.Shared.Infrastructure.Hosting;

public class PlatformHostingTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void FromDatabaseUrl_RailwayPrivateUrl_BuildsNpgsqlStringWithoutTls()
    {
        // Arrange
        const string url = "postgresql://postgres:p%40ss@postgres.railway.internal:5432/railway";

        // Act
        var cs = new NpgsqlConnectionStringBuilder(PlatformHosting.FromDatabaseUrl(url));

        // Assert
        Assert.Equal(("postgres.railway.internal", 5432, "railway", "postgres", "p@ss", SslMode.Disable),
            (cs.Host, cs.Port, cs.Database, cs.Username, cs.Password, cs.SslMode));
    }

    [Fact]
    public void ResolveConnectionString_ExplicitConnection_WinsOverDatabaseUrl()
    {
        // Arrange
        var config = Config(("ConnectionStrings:DefaultConnection", "Host=a;Database=b"), ("DATABASE_URL", "postgres://u:p@h:1/d"));

        // Act
        var cs = PlatformHosting.ResolveConnectionString(config);

        // Assert
        Assert.Equal("Host=a;Database=b", cs);
    }

    [Fact]
    public void ResolveConnectionString_NothingConfigured_ThrowsClearError()
    {
        // Arrange
        var config = Config(("ConnectionStrings:DefaultConnection", ""));

        // Act
        var act = () => PlatformHosting.ResolveConnectionString(config);

        // Assert
        Assert.Contains("DATABASE_URL", Assert.Throws<InvalidOperationException>(act).Message);
    }
}
