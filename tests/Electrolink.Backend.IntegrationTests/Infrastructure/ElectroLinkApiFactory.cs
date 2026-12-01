using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace Electrolink.Backend.IntegrationTests.Infrastructure;

/// <summary>
///     Hosts the real API in memory against a disposable PostgreSQL container. The schema comes from the EF Core migrations
///     (Database:MigrateOnStartup), third-party providers use their disabled/null implementations, and rate limiting is off so
///     many anonymous calls from the same test client are not throttled.
/// </summary>
/// <remarks>
///     n8n is enabled against an unreachable local endpoint, so events are written to the outbox (and can be counted) but never
///     delivered. Stripe webhooks are accepted with <see cref="TestPaymentProvider.Signature"/>.
/// </remarks>
public sealed class ElectroLinkApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string StripeWebhookSecret = "whsec_integration_tests";

    /// <summary>Photo storage provider of the host (in memory).</summary>
    public FakeReportPhotoStorage Photos { get; } = new();

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder()
        .WithImage("postgres:16")
        .WithDatabase("electrolink_tests")
        .Build();

    public async Task InitializeAsync() => await _database.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // UseSetting feeds host configuration, which Program.cs already sees while it reads builder.Configuration (before Build()).
        builder.UseSetting("ConnectionStrings:DefaultConnection", _database.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("TokenSettings:Secret", "integration-tests-secret-at-least-32-characters");
        builder.UseSetting("InternalApi:Key", "integration-tests-internal-key");
        builder.UseSetting("ExternalProviders:Payment", "disabled");
        builder.UseSetting("ExternalProviders:FileStorage", "disabled");
        builder.UseSetting("RateLimiting:Enabled", "false");
        // Tests run the connection-loss sweep themselves (ConnectionLossMonitor.Run) so it cannot fire in unrelated tests.
        builder.UseSetting("Alerts:ConnectionLoss:Enabled", "false");
        // Tests run the photo sweep themselves (ReportPhotoMaintenance.Run).
        builder.UseSetting("ReportPhotos:MaintenanceEnabled", "false");
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.UseSetting("N8n:BaseUrl", "http://localhost:9");
        builder.UseSetting("N8n:SigningSecret", "integration-tests-n8n-signing-secret-0123456789");
        builder.UseSetting("Stripe:WebhookSecret", StripeWebhookSecret);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPaymentProvider>();
            services.AddSingleton<IPaymentProvider, TestPaymentProvider>();
            services.RemoveAll<IReportPhotoStorage>();
            services.AddSingleton(Photos);
            services.AddSingleton<IReportPhotoStorage>(Photos);
        });
    }

    /// <summary>Runs <paramref name="query"/> against the test database in its own scope.</summary>
    public async Task<T> QueryDb<T>(Func<ElectroLinkDbContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<ElectroLinkDbContext>());
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }
}

/// <summary>All HTTP tests share one API host and one database; each test creates its own users (unique email, DNI).</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ElectroLinkApiFactory>
{
    public const string Name = "api";
}
