namespace Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;

/// <summary>Specialties of external maintenance technicians.</summary>
public static class TechnicianSpecialty
{
    public const string Electrical = "ELECTRICAL";
    public const string Refrigeration = "REFRIGERATION";
    public const string Hvac = "HVAC";
    public const string KitchenEquipment = "KITCHEN_EQUIPMENT";
    public const string General = "GENERAL";
    public static readonly IReadOnlyList<string> All = [Electrical, Refrigeration, Hvac, KitchenEquipment, General];
}

/// <summary>
///     External maintenance technician of a store's directory (US20). A contact record only: technicians have no
///     ElectroLink account and are reached through the n8n "maintenance.requested" workflow.
/// </summary>
public sealed class Technician
{
    public string Id { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public string Specialty { get; private set; } = null!;
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Company { get; private set; }
    public string? CertificationNumber { get; private set; }
    public DateOnly? CertificationExpiresOn { get; private set; }
    public bool IsAvailable { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    private Technician() { }

    public static Technician Register(string storeId, string fullName, string specialty, string? phone, string? email, string? company,
        string? certificationNumber, DateOnly? certificationExpiresOn, bool isAvailable, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(storeId)) throw new ArgumentException("storeId is required.");
        var t = new Technician { Id = "tech-" + Guid.NewGuid().ToString("N"), StoreId = storeId, CreatedAtUtc = nowUtc };
        t.Update(fullName, specialty, phone, email, company, certificationNumber, certificationExpiresOn, isAvailable, nowUtc);
        return t;
    }

    public void Update(string fullName, string specialty, string? phone, string? email, string? company, string? certificationNumber,
        DateOnly? certificationExpiresOn, bool isAvailable, DateTime nowUtc)
    {
        FullName = Text(fullName, 2, 120, "fullName")!;
        var s = (specialty ?? "").Trim().ToUpperInvariant();
        if (!TechnicianSpecialty.All.Contains(s)) throw new ArgumentException("specialty must be one of " + string.Join(", ", TechnicianSpecialty.All) + ".");
        Specialty = s;
        Phone = Optional(phone, 6, 30, "phone");
        Email = Optional(email, 5, 160, "email");
        if (Email != null && (!Email.Contains('@') || Email.Contains(' '))) throw new ArgumentException("email is not valid.");
        if (Phone == null && Email == null) throw new ArgumentException("A phone or an email is required to contact the technician.");
        Company = Optional(company, 1, 120, "company");
        CertificationNumber = Optional(certificationNumber, 1, 60, "certificationNumber");
        CertificationExpiresOn = certificationExpiresOn;
        IsAvailable = isAvailable;
        UpdatedAtUtc = nowUtc;
    }

    public void SetAvailability(bool isAvailable, DateTime nowUtc) { IsAvailable = isAvailable; UpdatedAtUtc = nowUtc; }

    /// <summary>Certified (no expiry recorded, or not expired on the given day).</summary>
    public bool HasValidCertification(DateOnly today) => CertificationNumber != null && (CertificationExpiresOn == null || CertificationExpiresOn >= today);

    private static string? Optional(string? value, int min, int max, string field) =>
        string.IsNullOrWhiteSpace(value) ? null : Text(value, min, max, field);

    private static string? Text(string? value, int min, int max, string field)
    {
        var v = (value ?? "").Trim();
        if (v.Length < min || v.Length > max) throw new ArgumentException($"{field} must contain between {min} and {max} characters.");
        return v;
    }
}

public interface ITechnicianRepository
{
    void Add(Technician technician);
    Task<Technician?> Find(string storeId, string technicianId, CancellationToken ct);
    Task<List<Technician>> ListByStore(string storeId, CancellationToken ct);
    void Remove(Technician technician);
    /// <summary>Whether the technician is assigned to an alert that is not resolved.</summary>
    Task<bool> HasActiveAssignment(string technicianId, CancellationToken ct);
    Task Save(CancellationToken ct);
}
