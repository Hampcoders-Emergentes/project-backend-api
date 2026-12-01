using Hampcoders.Electrolink.API.Shared.Infrastructure.Hosting;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.ErrorHandling;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.RateLimiting;
using Hampcoders.Electrolink.API.StoreAssets.Infrastructure.Configuration;
using Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Configuration;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Configuration;
using Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Configuration;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Configuration;
using Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Configuration;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Infrastructure.Interfaces.ASP.Configuration.Extensions;
using Hampcoders.Electrolink.API.Profiles.Infrastructure.Interfaces.ASP.Configuration.Extensions;
using Hampcoders.Electrolink.API.Subscriptions.Infrastructure.Interfaces.ASP.Configuration.Extensions;
using Hampcoders.Electrolink.API.Analytics.Infrastructure.Interfaces.ASP.Configuration.Extensions;
using Hampcoders.Electrolink.API.Shared.Infrastructure;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Auditing;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Extensions;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Tokens.JWT.Configuration;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Realtime;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Concurrency;
using Hampcoders.Electrolink.API.Shared.Infrastructure.OpenApi;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.Configuration;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.BackgroundServices;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using MediatR; 
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Npgsql;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.Idempotency;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Tokens.Claims;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRouting(options => options.LowercaseUrls = true);
builder.Services.AddControllers(options => options.Conventions.Add(new KebabCaseRouteNamingConvention()))
    .AddJsonOptions(options =>
    {
        // Every enum crosses the wire by its member name (requests still accept the numeric value).
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
    });
// Same enum policy for JSON written outside MVC (minimal endpoints, Results.Json).
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// One RFC 7807 error envelope for every status code (exceptions, MVC results, status code pages, IAM middleware, JWT).
builder.Services.AddUnifiedErrorHandling();
// Idempotency-Key support for creation endpoints marked [IdempotentEndpoint].
builder.Services.AddIdempotentEndpoints();
// Global /api throttling (per user, or per IP when anonymous) and the shared 429 response (Retry-After + RATE_LIMITED).
builder.Services.AddApiRateLimiting(builder.Configuration);
// 409 REPORT_IN_PROGRESS for a report requested again while the same one is still being generated.
builder.Services.AddSingleton<Hampcoders.Electrolink.API.Shared.Infrastructure.Concurrency.ReportGenerationGuard>();

NpgsqlConnection.GlobalTypeMapper.EnableDynamicJson();

// Railway: listen on $PORT; database from ConnectionStrings__DefaultConnection or DATABASE_URL.
builder.BindPlatformPort();
var connectionString = PlatformHosting.ResolveConnectionString(builder.Configuration);

// One EF Core context for the whole monolith; schema comes only from its migrations.
builder.Services.AddDbContext<ElectroLinkDbContext>(options =>
{
    options.UseNpgsql(connectionString);

    if (builder.Environment.IsDevelopment())
        options.LogTo(Console.WriteLine, LogLevel.Information)
            .EnableSensitiveDataLogging()
            .EnableDetailedErrors();
    else
        options.LogTo(Console.WriteLine, LogLevel.Error);
});

// The 10 bounded contexts (IAM, Profiles, Subscriptions and Analytics are registered below).
builder.Services.AddStoreAssets();
builder.Services.AddIoTDevices(builder.Configuration);
builder.Services.AddElectricalMonitoring();
builder.Services.AddAlertManagement(builder.Configuration);
builder.Services.AddNotifications(builder.Configuration);
builder.Services.AddEnergyMaintenance(builder.Configuration);

// OpenAPI document (built in) rendered by Scalar at /scalar/v1; spec at /openapi/v1.json
builder.Services.AddOpenApi("v1", options =>
{
    options.AddDocumentTransformer<Hampcoders.Electrolink.API.Shared.Infrastructure.OpenApi.BearerSecurityDocumentTransformer>();
    options.AddOperationTransformer<Hampcoders.Electrolink.API.Shared.Infrastructure.OpenApi.SwaggerAnnotationsOperationTransformer>();
});

// CORS: explicit frontend origins from configuration, default Angular dev server.
// Cors:AllowedOrigins (array, per appsettings.{Environment}.json) plus Cors:AdditionalOrigins (comma/semicolon separated,
// convenient as the Cors__AdditionalOrigins environment variable of a deployment). No code change per environment.
const string FrontendCorsPolicy = "FrontendPolicy";
var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Concat((builder.Configuration["Cors:AdditionalOrigins"] ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
    .Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
if (allowedOrigins.Length == 0) allowedOrigins = ["http://localhost:4200"];
if (allowedOrigins.Contains("*"))
    throw new InvalidOperationException("Cors:AllowedOrigins must list explicit origins; '*' is not allowed with credentials.");
var malformedOrigin = allowedOrigins.FirstOrDefault(o => !Uri.TryCreate(o, UriKind.Absolute, out var uri)
    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || uri.AbsolutePath != "/");
if (malformedOrigin != null)
    throw new InvalidOperationException($"CORS origin '{malformedOrigin}' must be scheme://host[:port] with no path.");
builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()
            // Response headers the SPA must be able to read.
            .WithExposedHeaders("Location", "Retry-After", "Content-Disposition", RefreshedTokenHeader.Name, IdempotencyHeaders.Replayed));
});

// Shared
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
// In-process domain events, published after the unit of work commits.
builder.Services.AddScoped<Hampcoders.Electrolink.API.Shared.Application.Events.IDomainEventBus, Hampcoders.Electrolink.API.Shared.Infrastructure.Events.DomainEventBus>();
// Liveness probe for GET /health (Railway health check).
builder.Services.AddHealthChecks();

// Domain services for Monitoring

// Subscriptions and Payments Bounded Context


// Assets ACL

builder.AddIamContextServices();
builder.AddProfilesContextServices();
builder.AddSubscriptionServices();
builder.AddAnalyticsContextServices();
builder.Services.AddExternalProviders(builder.Configuration);

builder.Services.AddScoped<IOrphanedFileRepository, OrphanedFileRepository>();
builder.Services.AddHostedService<CleanupOrphanedFilesJob>();



builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        var tokenSettings = builder.Configuration.GetSection("TokenSettings").Get<Hampcoders.Electrolink.API.IAM.Infrastructure.Tokens.JWT.Configuration.TokenSettings>()
                            ?? new Hampcoders.Electrolink.API.IAM.Infrastructure.Tokens.JWT.Configuration.TokenSettings();
        if (string.IsNullOrWhiteSpace(tokenSettings.Secret))
            throw new InvalidOperationException("TokenSettings:Secret not configured.");

        // Same parameters as the IAM middleware: issuer, audience, lifetime and signature, zero clock skew.
        options.TokenValidationParameters = tokenSettings.CreateValidationParameters();

        // Browsers cannot set headers on WebSocket/SSE upgrades: SignalR sends the JWT as ?access_token=.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs/alerts"))
                    context.Token = accessToken;
                return Task.CompletedTask;
            }
        }.WithProblemDetailsResponses();
    });

// Profile/role claims are re-read from current state on each request, so a token issued before a profile completion,
// role change or tier change does not keep failing (stale-claims 401/403).
builder.Services.AddCurrentClaimsRefresh();

builder.Services.AddAuthorization();

builder.Services.AddMediatR(typeof(Program).Assembly);


builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Logging.AddConsole();

var app = builder.Build();


// DB schema: versioned EF Core migrations of ElectroLinkDbContext (fresh database = Baseline migration).
// Set Database:MigrateOnStartup=false to apply migrations as a separate deployment step instead.
if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<ElectroLinkDbContext>().Database.Migrate();
}

// Middleware
app.UseUnifiedErrorHandling();
app.UseForwardedHeaders();
app.UseCors(FrontendCorsPolicy);

if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

//app.UseHttpsRedirection();
app.UseAuthentication();
// Before request authorization, so the 401/403 responses it produces are audited too.
app.UseAuditLogging();
app.UseRequestAuthorization();
app.UseAuthorization();
// After authentication so the global limiter partitions by user; also runs the endpoint policies (public demo form).
app.UseRateLimiter();
app.MapControllers();
// Real-time alerts/store events (CORS policy FrontendPolicy is applied globally by UseCors above).
// Open to managers and workers; the hub scopes a worker to the store of its account.
app.MapHub<Hampcoders.Electrolink.API.Notifications.Infrastructure.Realtime.AlertsHub>("/hubs/alerts")
    .WithMetadata(new WorkerAccessAttribute(workersOnly: false));
// RequestAuthorizationMiddleware only honours the IAM attribute, so the docs endpoints are marked with it.
var anonymousDocs = new Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AllowAnonymousAttribute();
app.MapOpenApi().WithMetadata(anonymousDocs);
app.MapScalarApiReference(options => options
    .WithTitle("Electrolink API")
    .AddPreferredSecuritySchemes("Bearer")).WithMetadata(anonymousDocs);
// RequestAuthorizationMiddleware only honours the IAM attribute; the framework's .AllowAnonymous() still gets a 401.
app.MapHealthChecks("/health")
    .WithMetadata(new Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AllowAnonymousAttribute());

// Uncomment the following line to enable OpenAPI documentation (Development Server)
// app.Urls.Add("http://*:8088");
//app.Urls.Add("http://*:8080");
app.Run();
