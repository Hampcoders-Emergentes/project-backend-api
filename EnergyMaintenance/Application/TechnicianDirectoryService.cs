using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Application;

public sealed record TechnicianInput(string FullName, string Specialty, string? Phone, string? Email, string? Company,
    string? CertificationNumber, DateOnly? CertificationExpiresOn, bool IsAvailable);

public sealed record TechnicianResource(string Id, string StoreId, string FullName, string Specialty, string? Phone, string? Email,
    string? Company, string? CertificationNumber, DateOnly? CertificationExpiresOn, bool IsCertified, bool IsAvailable, DateTime UpdatedAtUtc);

/// <summary>External technician directory of a store (US20): contacts, specialty, certification and availability.</summary>
public sealed class TechnicianDirectoryService(IStoreAccessFacade stores, ITechnicianRepository repository)
{
    public const int MaxTechniciansPerStore = 200;

    public async Task<TechnicianResource> Register(UserId actor, string storeId, TechnicianInput input, CancellationToken ct)
    {
        await stores.RequireStore(actor, storeId, ct);
        if ((await repository.ListByStore(storeId, ct)).Count >= MaxTechniciansPerStore)
            throw new ArgumentException($"A store can list at most {MaxTechniciansPerStore} technicians.");
        var t = Technician.Register(storeId, input.FullName, input.Specialty, input.Phone, input.Email, input.Company,
            input.CertificationNumber, input.CertificationExpiresOn, input.IsAvailable, DateTime.UtcNow);
        repository.Add(t);
        await repository.Save(ct);
        return Resource(t);
    }

    public async Task<IReadOnlyList<TechnicianResource>> List(UserId actor, string storeId, string? specialty, bool? available, CancellationToken ct)
    {
        await stores.RequireStore(actor, storeId, ct);
        var s = specialty?.Trim().ToUpperInvariant();
        return (await repository.ListByStore(storeId, ct))
            .Where(t => s == null || t.Specialty == s).Where(t => available == null || t.IsAvailable == available)
            .Select(Resource).ToList();
    }

    public async Task<TechnicianResource> Update(UserId actor, string storeId, string technicianId, TechnicianInput input, CancellationToken ct)
    {
        var t = await Require(actor, storeId, technicianId, ct);
        t.Update(input.FullName, input.Specialty, input.Phone, input.Email, input.Company, input.CertificationNumber,
            input.CertificationExpiresOn, input.IsAvailable, DateTime.UtcNow);
        await repository.Save(ct);
        return Resource(t);
    }

    public async Task<TechnicianResource> SetAvailability(UserId actor, string storeId, string technicianId, bool isAvailable, CancellationToken ct)
    {
        var t = await Require(actor, storeId, technicianId, ct);
        t.SetAvailability(isAvailable, DateTime.UtcNow);
        await repository.Save(ct);
        return Resource(t);
    }

    /// <summary>Removes the technician from the directory; refused while they are assigned to an unresolved alert.</summary>
    public async Task Delete(UserId actor, string storeId, string technicianId, CancellationToken ct)
    {
        var t = await Require(actor, storeId, technicianId, ct);
        if (await repository.HasActiveAssignment(t.Id, ct))
            throw new StateConflictException("The technician is assigned to an unresolved alert; reassign or resolve it first.",
                ErrorCodes.TechnicianAssigned);
        repository.Remove(t);
        await repository.Save(ct);
    }

    private async Task<Technician> Require(UserId actor, string storeId, string technicianId, CancellationToken ct)
    {
        await stores.RequireStore(actor, storeId, ct);
        return await repository.Find(storeId, technicianId ?? "", ct) ?? throw new HierarchyNotFoundException();
    }

    internal static TechnicianResource Resource(Technician t) => new(t.Id, t.StoreId, t.FullName, t.Specialty, t.Phone, t.Email, t.Company,
        t.CertificationNumber, t.CertificationExpiresOn, t.HasValidCertification(DateOnly.FromDateTime(DateTime.UtcNow)), t.IsAvailable, t.UpdatedAtUtc);
}
