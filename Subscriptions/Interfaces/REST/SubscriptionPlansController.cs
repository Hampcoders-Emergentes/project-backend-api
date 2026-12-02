using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST;

/// <summary>Bound from "Subscriptions:Plans": public list prices (per store, per month).</summary>
public sealed class PlanPricingSettings
{
    public string Currency { get; set; } = "PEN";
    public decimal? BasicMonthlyPerStore { get; set; }
    public decimal? PremiumMonthlyPerStore { get; set; }
    public decimal? PremiumAnnualPerStore { get; set; }
}

/// <param name="Price">Null when the plan is quoted by sales (ENTERPRISE) or pricing is unavailable.</param>
public sealed record PlanPriceResource(string Currency, decimal? MonthlyPerStore, decimal? AnnualPerStore);
public sealed record PlanResource(string Code, string Name, int? MaxStores, int? MaxEquipmentPerStore, int? MaxSensorsPerStore,
    int? MaxWorkersPerStore, IReadOnlyList<string> Features, PlanPriceResource? Price, bool PurchasableOnline, string? ContactUrl);
public sealed record ComplianceEvidenceResource(string Title, string Description);

/// <param name="PricingAvailable">False when prices could not be loaded; plans and the contact option are still shown.</param>
public sealed record PlanCatalogResource(bool PricingAvailable, string? PricingMessage, IReadOnlyList<PlanResource> Plans,
    IReadOnlyList<ComplianceEvidenceResource> ComplianceEvidence, string ContactUrl);

/// <summary>Public plan catalog for visitors. No authentication.</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/subscriptions/plans")]
[Produces("application/json")]
public sealed class SubscriptionPlansController(Microsoft.Extensions.Options.IOptionsSnapshot<PlanPricingSettings> pricing,
    ILogger<SubscriptionPlansController> logger) : ControllerBase
{
    public const string ContactUrl = "/api/v1/contact-requests";

    [HttpGet]
    [AllowAnonymous]
    public ActionResult<PlanCatalogResource> Get()
    {
        PlanPricingSettings? prices = null;
        try { prices = pricing.Value; }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            logger.LogWarning(ex, "[Subscriptions] Plan pricing configuration could not be read");
        }
        var available = prices is { BasicMonthlyPerStore: not null, PremiumMonthlyPerStore: not null };
        var plans = PlanCatalog.All.Select(l => new PlanResource(l.Plan, Name(l.Plan), l.MaxStores, l.MaxEquipmentPerStore, l.MaxSensorsPerStore,
            l.MaxWorkersPerStore, PlanCatalog.Features(l.Plan), available ? Price(l.Plan, prices!) : null, l.Plan != "ENTERPRISE" && available,
            l.Plan == "ENTERPRISE" || !available ? ContactUrl : null)).ToList();
        Response.Headers.CacheControl = "public, max-age=300";
        return Ok(new PlanCatalogResource(available, available ? null : "Pricing is temporarily unavailable. Contact us for a quote.",
            plans, Evidence, ContactUrl));
    }

    private static string Name(string code) => code switch { "BASIC" => "Basic", "PREMIUM" => "Premium", _ => "Enterprise" };

    private static PlanPriceResource? Price(string code, PlanPricingSettings p) => code switch
    {
        "BASIC" => new(p.Currency, p.BasicMonthlyPerStore, null),
        "PREMIUM" => new(p.Currency, p.PremiumMonthlyPerStore, p.PremiumAnnualPerStore),
        _ => null
    };

    private static readonly IReadOnlyList<ComplianceEvidenceResource> Evidence =
    [
        new("OHS compliance dossier", "Signed PDF with alarms, resolutions, checklists and certificates for labour inspections (Ley 29783)."),
        new("Weekly safety checklists", "Recorded electrical safety checks with a 0-100 compliance score."),
        new("Maintenance certificates", "Technician certificates per equipment with expiry reminders."),
        new("Audit trail", "Who acknowledged, assigned and resolved each electrical event.")
    ];
}
