using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP;
using System.Text.Json;
using System.Threading.Channels;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Auditing;

/// <summary>In-memory buffer between the request pipeline and the database, so auditing never delays a response.</summary>
public sealed class AuditLogQueue
{
    private readonly Channel<AuditLogEntry> _channel = Channel.CreateBounded<AuditLogEntry>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>False when the buffer is full and the entry was dropped.</summary>
    public bool TryEnqueue(AuditLogEntry entry) => _channel.Writer.TryWrite(entry);
    public ChannelReader<AuditLogEntry> Reader => _channel.Reader;
}

/// <summary>Persists queued audit entries in batches, after taking a snapshot of each actor's display name.</summary>
public sealed class AuditLogWriter(AuditLogQueue queue, IServiceScopeFactory scopes, ILogger<AuditLogWriter> logger) : BackgroundService
{
    private const int BatchSize = 200;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<AuditLogEntry>(BatchSize);
        while (await queue.Reader.WaitToReadAsync(stoppingToken))
        {
            while (batch.Count < BatchSize && queue.Reader.TryRead(out var entry)) batch.Add(entry);
            try
            {
                using var scope = scopes.CreateScope();
                try { await scope.ServiceProvider.GetRequiredService<AuditActorDirectory>().SnapshotNames(batch, stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A missing name must never cost the entry itself.
                    logger.LogWarning(ex, "[Audit] Could not resolve actor names");
                }
                await scope.ServiceProvider.GetRequiredService<IAuditLogRepository>().AppendAsync(batch, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[Audit] Could not persist {Count} audit entries", batch.Count);
            }
            batch.Clear();
        }
    }
}

/// <summary>Resolves the display name of managers and admins (profile full name, else e-mail) when their entries are written.</summary>
public sealed class AuditActorDirectory(ElectroLinkDbContext context)
{
    public async Task SnapshotNames(IReadOnlyCollection<AuditLogEntry> entries, CancellationToken ct)
    {
        var pending = entries.Where(e => e.ActorName == null && e.UserId != null).GroupBy(e => e.UserId!).ToList();
        foreach (var group in pending)
        {
            if (!group.Key.StartsWith("us-", StringComparison.Ordinal)) continue;
            var userId = UserId.From(group.Key);
            var name = await context.Profiles.AsNoTracking().Where(p => p.UserId == userId && p.PersonalData != null)
                .Select(p => p.PersonalData!.FirstName + " " + p.PersonalData.LastName).FirstOrDefaultAsync(ct);
            name ??= await context.Set<User>().AsNoTracking().Where(u => u.Id == userId)
                .Select(u => u.Email.Value).FirstOrDefaultAsync(ct);
            foreach (var entry in group) entry.SnapshotActorName(name);
        }
    }
}

/// <summary>
///     Records the security and operational events of each store. Logged: every non-GET request, every 401/403 response,
///     every authentication endpoint call and report downloads. Not logged: successful machine traffic (device key, internal
///     API key), successful reads (unless Audit:IncludeReads is true; they are then tagged HTTP_READ), CORS preflights,
///     health, docs and realtime hub traffic. A 401 is never attributed to a store: without a valid session the caller's
///     store is unknown, and a store's log must not fill with anonymous noise. Must run before the IAM request
///     authorization middleware so its 401/403 responses are seen.
/// </summary>
public sealed class AuditLoggingMiddleware(RequestDelegate next, AuditLogQueue queue, IConfiguration configuration,
    ILogger<AuditLoggingMiddleware> logger)
{
    private static readonly string[] IgnoredPrefixes = ["/hubs", "/health", "/openapi", "/scalar"];
    private static readonly string[] AuthenticationPrefixes = ["/api/v1/authentication", "/api/v1/auth"];
    internal static readonly JsonSerializerOptions ChangesJson = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var path = context.Request.Path;
        if (HttpMethods.IsOptions(method) || HttpMethods.IsHead(method) || IgnoredPrefixes.Any(p => path.StartsWithSegments(p)))
        {
            await next(context);
            return;
        }
        var threw = false;
        try { await next(context); }
        catch { threw = true; throw; }
        finally { Capture(context, threw); }
    }

    private void Capture(HttpContext context, bool threw)
    {
        try
        {
            var request = context.Request;
            // An unhandled exception leaves the default 200 on the response object while the client gets a 500.
            var code = threw && !context.Response.HasStarted ? StatusCodes.Status500InternalServerError : context.Response.StatusCode;
            var isAuthentication = AuthenticationPrefixes.Any(p => request.Path.StartsWithSegments(p));
            var unauthorized = code == StatusCodes.Status401Unauthorized;
            var denied = unauthorized || code == StatusCodes.Status403Forbidden;
            // Successful machine traffic (1 Hz telemetry, internal dispatch) is not audited; its failures are.
            var machine = context.Features.Get<MachineAuthenticationFeature>();
            var isRead = HttpMethods.IsGet(request.Method);
            var sensitiveRead = request.Path.Value?.EndsWith("/download", StringComparison.OrdinalIgnoreCase) == true;
            var includeReads = configuration.GetValue("Audit:IncludeReads", false);
            if (!denied && !isAuthentication && (machine != null || (isRead && !includeReads && !sensitiveRead))) return;

            var status = code < 400 ? AuditStatus.Success
                : unauthorized ? AuditStatus.Unauthorized
                : code == StatusCodes.Status403Forbidden ? AuditStatus.Forbidden
                : AuditStatus.Failed;
            var action = isAuthentication ? AuditAction.Authenticate : request.Method.ToUpperInvariant() switch
            {
                "GET" => AuditAction.Read, "POST" => AuditAction.Create, "PUT" or "PATCH" => AuditAction.Update,
                "DELETE" => AuditAction.Delete, _ => AuditAction.Read
            };
            var endpoint = context.GetEndpoint() as RouteEndpoint;
            var template = endpoint?.RoutePattern.RawText ?? request.Path.Value ?? "/";
            var user = context.Items["User"] as User;
            var recorded = HttpAuditTrail.Recorded(context);
            var routeStore = request.RouteValues.TryGetValue("storeId", out var value) ? value as string : null;
            var candidate = routeStore ?? recorded?.StoreId ?? AuditContext.StoreOf(context) ?? user?.Worker?.StoreId;
            // Without a valid session the store cannot be trusted: keep 401s out of every store's log.
            var storeId = !unauthorized && candidate != null && candidate.StartsWith("store-", StringComparison.Ordinal) && candidate.Length <= 38
                ? candidate : null;

            var details = Describe(context, request.Method, template, code, status, isAuthentication, denied, user, machine, recorded);
            var entry = AuditLogEntry.Record(user?.Id.Value, storeId, action, template, request.Method, request.Path.Value ?? "/", code, status,
                context.Connection.RemoteIpAddress?.ToString(), DateTime.UtcNow, details);
            if (!queue.TryEnqueue(entry)) logger.LogWarning("[Audit] Buffer full; entry for {Path} dropped", request.Path.Value);
        }
        catch (Exception ex)
        {
            // Auditing must never break a request.
            logger.LogError(ex, "[Audit] Could not capture audit entry");
        }
    }

    private static AuditDetails Describe(HttpContext context, string method, string template, int code, string status, bool isAuthentication,
        bool denied, User? user, MachineAuthenticationFeature? machine, AuditEvent? recorded)
    {
        var route = AuditRouteCatalog.Describe(method, template);
        var role = user == null ? (machine != null ? AuditActorRoles.System : null) : RoleOf(user.Role);
        var channel = machine?.Kind == MachineAuthenticationFeature.Device ? AuditClientChannels.IoT
            : machine != null ? AuditClientChannels.System
            : user?.Role == AccessRole.Worker || (user == null && template.Contains("worker", StringComparison.OrdinalIgnoreCase))
                ? AuditClientChannels.Mobile
                : AuditClientChannels.Web;
        var actorName = user?.Worker?.FullName ?? (machine != null ? "System" : null);
        var targetId = route.TargetRouteKey != null && context.Request.RouteValues.TryGetValue(route.TargetRouteKey, out var id) ? id as string : null;

        if (denied)
        {
            var reason = status == AuditStatus.Unauthorized ? "not authenticated" : "not allowed";
            return new(AuditEventTypes.AccessDenied, AuditCategories.Security,
                $"Access denied ({code}, {reason}): {method.ToUpperInvariant()} {context.Request.Path.Value}", actorName, role,
                route.TargetType, targetId, null, null, channel);
        }
        if (isAuthentication && code >= 400 && route.EventType == AuditEventTypes.SignIn)
            return new(AuditEventTypes.SignInFailed, AuditCategories.Security, $"Sign-in failed ({code})", actorName, role, "User", null, null,
                null, channel);
        if (recorded != null && code < 400)
            return new(recorded.EventType, recorded.Category, recorded.Summary, actorName, role, recorded.TargetType ?? route.TargetType,
                recorded.TargetId ?? targetId, recorded.TargetName,
                recorded.Changes is { Count: > 0 } ? JsonSerializer.Serialize(recorded.Changes, ChangesJson) : null, channel);
        var summary = code < 400 ? route.Verb : $"{route.Verb}: failed ({code})";
        return new(route.EventType, route.Category, summary, actorName, role, route.TargetType, targetId, null, null, channel);
    }

    private static string RoleOf(AccessRole role) => role switch
    {
        AccessRole.Manager => AuditActorRoles.Manager,
        AccessRole.Worker => AuditActorRoles.Worker,
        _ => AuditActorRoles.Admin
    };
}

/// <summary>
///     <see cref="IAuditTrail"/> of the API: inside a request the event is kept on the request and merged into its audit
///     entry; outside a request (background jobs) it is queued as a System entry of the event's store.
/// </summary>
public sealed class HttpAuditTrail(IHttpContextAccessor accessor, AuditLogQueue queue, ILogger<HttpAuditTrail> logger) : IAuditTrail
{
    private const string EventKey = "Audit:Event";

    public void Record(AuditEvent auditEvent)
    {
        var context = accessor.HttpContext;
        var machine = context?.Features.Get<MachineAuthenticationFeature>();
        // Successful machine requests are not audited themselves, so their side effects are written as System entries.
        if (context != null && machine == null)
        {
            context.Items[EventKey] = auditEvent;
            return;
        }
        if (auditEvent.StoreId == null) return;
        var channel = machine?.Kind == MachineAuthenticationFeature.Device ? AuditClientChannels.IoT : AuditClientChannels.System;
        try
        {
            var changes = auditEvent.Changes is { Count: > 0 } ? JsonSerializer.Serialize(auditEvent.Changes, AuditLoggingMiddleware.ChangesJson) : null;
            var entry = AuditLogEntry.Record(null, auditEvent.StoreId, AuditAction.Create, "system", "SYSTEM", "/", 0, AuditStatus.Success, null,
                DateTime.UtcNow, new AuditDetails(auditEvent.EventType, auditEvent.Category, auditEvent.Summary, "System", AuditActorRoles.System,
                    auditEvent.TargetType, auditEvent.TargetId, auditEvent.TargetName, changes, channel));
            if (!queue.TryEnqueue(entry)) logger.LogWarning("[Audit] Buffer full; system entry {EventType} dropped", auditEvent.EventType);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[Audit] Could not record system entry {EventType}", auditEvent.EventType);
        }
    }

    internal static AuditEvent? Recorded(HttpContext context) => context.Items.TryGetValue(EventKey, out var value) ? value as AuditEvent : null;
}

/// <summary>
///     Lets an endpoint whose route has no store (e.g. /alerts/{alertId}/assign) attribute its audit entry to the store
///     the affected resource belongs to, once the endpoint has resolved it.
/// </summary>
public static class AuditContext
{
    private const string StoreKey = "Audit:StoreId";

    public static void SetStore(HttpContext context, string storeId) => context.Items[StoreKey] = storeId;

    internal static string? StoreOf(HttpContext context) => context.Items.TryGetValue(StoreKey, out var value) ? value as string : null;
}

public static class AuditLoggingExtensions
{
    public static IApplicationBuilder UseAuditLogging(this IApplicationBuilder app) => app.UseMiddleware<AuditLoggingMiddleware>();
}
