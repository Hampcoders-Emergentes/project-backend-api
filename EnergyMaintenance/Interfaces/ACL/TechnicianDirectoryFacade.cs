using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.ACL;

public sealed record TechnicianContact(string TechnicianId, string FullName, string Specialty, string? Phone, string? Email,
    string? Company, bool IsCertified, bool IsAvailable);

/// <summary>Public ACL of Energy &amp; Maintenance: technician lookup and alternatives for alert assignment (US20).</summary>
public interface ITechnicianDirectoryFacade
{
    /// <summary>The technician of the store's directory, or null.</summary>
    Task<TechnicianContact?> Find(string storeId, string technicianId, CancellationToken ct);

    /// <summary>Available technicians of the store other than the excluded one: same specialty first, then certified ones.</summary>
    Task<IReadOnlyList<TechnicianContact>> AvailableAlternatives(string storeId, string? preferredSpecialty, string? excludeTechnicianId,
        int take, CancellationToken ct);
}

public sealed class TechnicianDirectoryFacade(ITechnicianRepository repository) : ITechnicianDirectoryFacade
{
    public async Task<TechnicianContact?> Find(string storeId, string technicianId, CancellationToken ct) =>
        await repository.Find(storeId, technicianId, ct) is { } t ? Contact(t) : null;

    public async Task<IReadOnlyList<TechnicianContact>> AvailableAlternatives(string storeId, string? preferredSpecialty,
        string? excludeTechnicianId, int take, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return (await repository.ListByStore(storeId, ct))
            .Where(t => t.IsAvailable && t.Id != excludeTechnicianId)
            .OrderByDescending(t => t.Specialty == preferredSpecialty).ThenByDescending(t => t.HasValidCertification(today))
            .ThenBy(t => t.FullName, StringComparer.Ordinal)
            .Take(Math.Clamp(take, 1, 20)).Select(Contact).ToList();
    }

    private static TechnicianContact Contact(Technician t) => new(t.Id, t.FullName, t.Specialty, t.Phone, t.Email, t.Company,
        t.HasValidCertification(DateOnly.FromDateTime(DateTime.UtcNow)), t.IsAvailable);
}
