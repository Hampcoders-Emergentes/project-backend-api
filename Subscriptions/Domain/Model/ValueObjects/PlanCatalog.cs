namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;

/// <summary>Limits of a plan; null means unlimited. Equipment and sensor limits apply to each store.</summary>
public sealed record PlanLimits(string Plan, int? MaxStores, int? MaxEquipmentPerStore, int? MaxSensorsPerStore, int? MaxWorkersPerStore);

/// <summary>Per-store plans.</summary>
public static class PlanCatalog
{
    public static readonly PlanLimits Basic = new("BASIC", 1, 10, 10, 10);
    public static readonly PlanLimits Premium = new("PREMIUM", 5, 60, 60, 50);
    public static readonly PlanLimits Enterprise = new("ENTERPRISE", null, null, null, null);
    public static readonly IReadOnlyList<PlanLimits> All = [Basic, Premium, Enterprise];

    public static PlanLimits For(PlanType plan) => plan.Value switch
    {
        EPlanType.Premium => Premium,
        EPlanType.Enterprise => Enterprise,
        _ => Basic
    };

    public static IReadOnlyList<string> Features(string plan) => plan switch
    {
        "BASIC" => ["Real-time electrical monitoring", "Critical leakage alerts (in-app and email)", "Weekly safety checklists",
            "30-day alert history"],
        "PREMIUM" => ["Everything in Basic", "SMS and webhook alert fallback", "Predictive maintenance and energy budgets",
            "Signed OHS compliance dossier (PDF)", "Technician directory and n8n automations"],
        _ => ["Everything in Premium", "Unlimited stores, equipment and sensors", "Dedicated onboarding and SLA", "Custom integrations"]
    };
}
