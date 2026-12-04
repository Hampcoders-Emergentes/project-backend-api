using System.Text.RegularExpressions;
using Hampcoders.Electrolink.API.Shared.Application.Auditing;

namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Auditing;

/// <param name="TargetRouteKey">Route value that identifies the target (e.g. equipmentId), if any.</param>
public sealed record AuditRouteDescription(string EventType, string Category, string? TargetType, string? TargetRouteKey, string Verb);

/// <summary>
///     Default business meaning of each endpoint, from its HTTP method and route template. Code that knows more (names,
///     before/after values) refines it through <see cref="IAuditTrail"/>; anything not listed falls back to a generic
///     <c>{TARGET}_CREATED|UPDATED|DELETED</c> event.
/// </summary>
public static partial class AuditRouteCatalog
{
    private sealed record Rule(string Method, Regex Template, string EventType, string Category, string? TargetType, string? TargetKey, string Verb);

    private static Rule R(string method, string pattern, string eventType, string category, string? targetType, string? targetKey, string verb) =>
        new(method, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), eventType, category, targetType, targetKey, verb);

    private static readonly Rule[] Rules =
    [
        // Authentication
        R("POST", @"auth/(worker/)?sign-in$", AuditEventTypes.SignIn, AuditCategories.Security, "User", null, "Signed in"),
        R("POST", @"auth/sign-up$", "USER_REGISTERED", AuditCategories.Security, "User", null, "Registered an account"),
        R("POST", @"auth/logout$", AuditEventTypes.SignOut, AuditCategories.Security, "User", null, "Signed out"),
        R("POST", @"auth/refresh(-claims)?$", "TOKEN_REFRESHED", AuditCategories.Security, "User", null, "Refreshed the session"),
        R("POST", @"auth/forgot-password$", "PASSWORD_RESET_REQUESTED", AuditCategories.Security, "User", null, "Requested a password reset"),
        R("POST", @"auth/reset-password$", "PASSWORD_RESET", AuditCategories.Security, "User", null, "Reset the password"),
        R("PUT", @"/password$", "PASSWORD_CHANGED", AuditCategories.Security, "User", null, "Changed the password"),
        // Worker accounts
        R("POST", @"(stores/\{storeId\}/workers|auth/worker)/?$", AuditEventTypes.WorkerCreated, AuditCategories.Security, "Worker", null, "Created a worker account"),
        R("POST", @"/\{workerId\}/deactivation$", AuditEventTypes.WorkerDeactivated, AuditCategories.Security, "Worker", "workerId", "Deactivated a worker account"),
        R("POST", @"/\{workerId\}/activation$", AuditEventTypes.WorkerReactivated, AuditCategories.Security, "Worker", "workerId", "Reactivated a worker account"),
        R("PUT", @"/\{workerId\}/pin$", AuditEventTypes.WorkerPinReset, AuditCategories.Security, "Worker", "workerId", "Reset a worker PIN"),
        R("PATCH", @"/\{workerId\}$", AuditEventTypes.WorkerUpdated, AuditCategories.Security, "Worker", "workerId", "Updated a worker account"),
        R("DELETE", @"/\{workerId\}$", AuditEventTypes.WorkerDeactivated, AuditCategories.Security, "Worker", "workerId", "Removed a worker account"),
        R("POST", @"auth/workers/join$", AuditEventTypes.WorkerJoinedViaQr, AuditCategories.Operations, "Worker", null, "Joined the store through the QR invite"),
        R("POST", @"stores/\{storeId\}/worker-invite/rotate$", AuditEventTypes.WorkerInviteRotated, AuditCategories.Security, "Store", "storeId", "Rotated the worker invite code"),
        // Alerts
        R("POST", @"alerts/\{alertId\}/(acknowledge|acknowledgement)$", AuditEventTypes.AlertAcknowledged, AuditCategories.Alerts, "Alert", "alertId", "Acknowledged an alert"),
        R("POST", @"alerts/\{alertId\}/assign$", AuditEventTypes.AlertAssigned, AuditCategories.Alerts, "Alert", "alertId", "Assigned an alert to a technician"),
        R("POST", @"alerts/\{alertId\}/resolve$", AuditEventTypes.AlertResolved, AuditCategories.Alerts, "Alert", "alertId", "Resolved an alert"),
        R("PUT", @"alerts/\{alertId\}/on-duty-worker$", AuditEventTypes.OnDutyWorkerChanged, AuditCategories.Alerts, "Alert", "alertId", "Changed the on-duty worker of an alert"),
        R("POST", @"anomaly-reports/\{reportId\}/photos/upload-url$", "REPORT_PHOTO_UPLOAD_REQUESTED", AuditCategories.Alerts, "AnomalyReport", "reportId", "Requested a photo upload for an anomaly report"),
        R("POST", @"anomaly-reports/\{reportId\}/photos$", "REPORT_PHOTO_ADDED", AuditCategories.Alerts, "AnomalyReport", "reportId", "Attached a photo to an anomaly report"),
        R("POST", @"anomaly-reports$", AuditEventTypes.AnomalyReported, AuditCategories.Alerts, "Equipment", "equipmentId", "Reported an equipment anomaly"),
        // Configuration
        R("PUT", @"/thresholds/?$", AuditEventTypes.ThresholdUpdated, AuditCategories.Configuration, "Equipment", "equipmentId", "Updated equipment thresholds"),
        R("PUT", @"/shutdown-protocol$", AuditEventTypes.ShutdownProtocolUpdated, AuditCategories.Configuration, "Equipment", "equipmentId", "Updated a shutdown protocol"),
        R("POST", @"/device-binding$", AuditEventTypes.SensorBound, AuditCategories.Configuration, "Equipment", "equipmentId", "Linked a sensor"),
        R("DELETE", @"/device-binding$", AuditEventTypes.SensorUnbound, AuditCategories.Configuration, "Equipment", "equipmentId", "Unlinked a sensor"),
        R("POST", @"devices/\{deviceId\}/decommission$", "DEVICE_DECOMMISSIONED", AuditCategories.Configuration, "Device", "deviceId", "Decommissioned a device"),
        R("POST", @"devices/\{deviceId\}/key-rotation$", "DEVICE_KEY_ROTATED", AuditCategories.Security, "Device", "deviceId", "Rotated a device key"),
        R("GET", @"devices/\{deviceId\}/key$", "DEVICE_KEY_REVEALED", AuditCategories.Security, "Device", "deviceId", "Viewed a device key"),
        R("POST", @"stores/\{storeId\}/devices/?$", "DEVICE_REGISTERED", AuditCategories.Configuration, "Device", null, "Registered a device"),
        R("PUT", @"notification-preferences/?$", "NOTIFICATION_ROUTES_UPDATED", AuditCategories.Configuration, "Store", "storeId", "Updated alert notification routes"),
        R("POST", @"notification-routes/test/?$", "NOTIFICATION_TEST_SENT", AuditCategories.Operations, "Store", "storeId", "Sent a test notification"),
        R("PUT", @"notification-channels/?$", "NOTIFICATION_CHANNELS_UPDATED", AuditCategories.Configuration, "User", null, "Updated preferred notification channels"),
        R("PUT", @"analytics/budget$", "ENERGY_BUDGET_UPDATED", AuditCategories.Configuration, "Store", "storeId", "Updated the energy budget"),
        R("PUT", @"analytics/opening-hours$", "OPENING_HOURS_UPDATED", AuditCategories.Configuration, "Store", "storeId", "Updated the opening hours"),
        // Operations
        R("POST", @"panel[-/]pause/?$", AuditEventTypes.PanelPaused, AuditCategories.Operations, "Panel", null, "Paused the touch panel"),
        R("DELETE", @"panel[-/]pause/?$", AuditEventTypes.PanelResumed, AuditCategories.Operations, "Panel", null, "Ended the touch panel pause"),
        R("POST", @"(shift-handovers|handover)/?$", AuditEventTypes.ShiftHandoverRecorded, AuditCategories.Operations, "ShiftHandover", null, "Recorded a shift handover"),
        R("POST", @"analytics/reports$", AuditEventTypes.ReportGenerated, AuditCategories.Operations, "EnergyReport", null, "Generated an energy report"),
        R("POST", @"analytics/report-jobs$", AuditEventTypes.ReportRequested, AuditCategories.Operations, "EnergyReport", null, "Queued an energy report"),
        R("GET", @"analytics/reports/\{reportId\}/download$", AuditEventTypes.ReportExported, AuditCategories.Operations, "EnergyReport", "reportId", "Downloaded an energy report"),
        // Compliance
        R("POST", @"compliance/checklists$", AuditEventTypes.ComplianceSubmitted, AuditCategories.Compliance, "Checklist", null, "Saved a safety checklist"),
        R("POST", @"/certificates$", AuditEventTypes.CertificateRegistered, AuditCategories.Compliance, "Equipment", "equipmentId", "Registered a maintenance certificate"),
        R("POST", @"/certificates/upload$", AuditEventTypes.CertificateRegistered, AuditCategories.Compliance, "Equipment", "equipmentId", "Registered a maintenance certificate with its file"),
        R("POST", @"compliance/inspectors$", AuditEventTypes.InspectorCreated, AuditCategories.Compliance, "Inspector", null, "Saved a checklist inspector"),
        R("PUT", @"compliance/inspectors/\{inspectorId\}$", AuditEventTypes.InspectorUpdated, AuditCategories.Compliance, "Inspector", "inspectorId", "Updated a checklist inspector"),
        R("DELETE", @"compliance/inspectors/\{inspectorId\}$", AuditEventTypes.InspectorDeleted, AuditCategories.Compliance, "Inspector", "inspectorId", "Removed a checklist inspector"),
        R("POST", @"compliance/signature/?$", AuditEventTypes.SignatureRegistered, AuditCategories.Compliance, "Signature", null, "Registered the manager signature"),
        R("POST", @"compliance/reports/generate$", AuditEventTypes.ReportGenerated, AuditCategories.Compliance, "OhsReport", null, "Generated the OHS safety report"),
        R("POST", @"compliance/report-jobs$", AuditEventTypes.ReportRequested, AuditCategories.Compliance, "OhsReport", null, "Queued the OHS safety report"),
        R("GET", @"compliance/reports/\{reportId\}/download$", AuditEventTypes.ReportExported, AuditCategories.Compliance, "OhsReport", "reportId", "Downloaded the OHS safety report"),
    ];

    /// <summary>Last literal segment → target type of generic CRUD events.</summary>
    private static readonly Dictionary<string, (string Type, string? Key, string Category)> Targets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["stores"] = ("Store", "storeId", AuditCategories.Configuration),
        ["areas"] = ("Area", "areaId", AuditCategories.Configuration),
        ["equipment"] = ("Equipment", "equipmentId", AuditCategories.Configuration),
        ["technicians"] = ("Technician", "technicianId", AuditCategories.Configuration),
        ["assignments"] = ("StaffShift", "shiftId", AuditCategories.Operations),
        ["availability"] = ("Technician", "technicianId", AuditCategories.Configuration),
        ["profiles"] = ("Profile", null, AuditCategories.Security),
        ["subscriptions"] = ("Subscription", null, AuditCategories.Configuration),
    };

    public static AuditRouteDescription Describe(string method, string template)
    {
        var normalized = template.TrimEnd('/');
        foreach (var rule in Rules)
            if (string.Equals(rule.Method, method, StringComparison.OrdinalIgnoreCase) && rule.Template.IsMatch(normalized))
                return new(rule.EventType, rule.Category, rule.TargetType, rule.TargetKey, rule.Verb);

        // Generic CRUD: the resource is the last literal segment, the target id the last route parameter.
        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var literal = segments.LastOrDefault(s => !s.StartsWith('{') && !string.Equals(s, "me", StringComparison.OrdinalIgnoreCase)) ?? "resource";
        var parameter = segments.LastOrDefault(s => s.StartsWith('{'))?.Trim('{', '}');
        var (type, key, category) = Targets.TryGetValue(literal, out var t)
            ? t
            : (Pascal(literal), parameter, AuditCategories.Operations);
        if (segments.LastOrDefault()?.StartsWith('{') == true) key = segments[^1].Trim('{', '}');
        var upper = Snake(type);
        return method.ToUpperInvariant() switch
        {
            "GET" => new(AuditEventTypes.ResourceRead, AuditCategories.HttpRead, type, key, $"Read {Words(type)}"),
            "POST" => new(upper + "_CREATED", category, type, key, $"Created {Words(type)}"),
            "PUT" or "PATCH" => new(upper + "_UPDATED", category, type, key, $"Updated {Words(type)}"),
            "DELETE" => new(upper + "_DELETED", category, type, key, $"Deleted {Words(type)}"),
            _ => new(upper + "_CHANGED", category, type, key, $"Changed {Words(type)}")
        };
    }

    private static string Pascal(string segment) => string.Concat(segment.Split('-', StringSplitOptions.RemoveEmptyEntries)
        .Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    private static string Snake(string pascal) => UpperBoundary().Replace(pascal, "$1_$2").ToUpperInvariant();
    private static string Words(string pascal) => "a " + UpperBoundary().Replace(pascal, "$1 $2").ToLowerInvariant();

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex UpperBoundary();
}
