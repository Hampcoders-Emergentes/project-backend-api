using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;
using Hampcoders.Electrolink.API.Analytics.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;

public sealed record SaveChecklistInspectorCommand(UserId Actor, string StoreId, string? InspectorId, string StaffCode, string FullName,
    string? JobTitle, bool IsDefault);
public sealed record ListChecklistInspectorsQuery(UserId Actor, string StoreId);
public sealed record DeleteChecklistInspectorCommand(UserId Actor, string StoreId, string InspectorId);

public sealed record ChecklistInspectorResource(string Id, string StoreId, string StaffCode, string FullName, string? JobTitle, bool IsDefault,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc);

/// <summary>
///     Saved inspectors of a store: who performs the weekly safety inspection. The first inspector saved becomes the default;
///     marking another one as default moves the flag. Checklists keep their own snapshot of the inspector.
/// </summary>
public sealed class ChecklistInspectorService(ComplianceStoreProfiles stores, IComplianceRecordsRepository repository, IAuditTrail? audit = null)
{
    /// <summary>Default inspector first, then alphabetical.</summary>
    public async Task<IReadOnlyList<ChecklistInspectorResource>> Handle(ListChecklistInspectorsQuery query, CancellationToken ct)
    {
        await stores.Profile(query.Actor, query.StoreId, ct);
        return (await repository.ListInspectors(query.StoreId, ct)).Select(Resource).ToList();
    }

    /// <summary>Registers an inspector (null <c>InspectorId</c>) or replaces the data of an existing one.</summary>
    /// <exception cref="ComplianceConflictException">The staff code is already used in the store, or the store holds the maximum number of inspectors.</exception>
    public async Task<ChecklistInspectorResource> Handle(SaveChecklistInspectorCommand command, CancellationToken ct)
    {
        await stores.Profile(command.Actor, command.StoreId, ct);
        var now = DateTime.UtcNow;
        var all = await repository.ListInspectors(command.StoreId, ct);
        var key = ChecklistInspector.KeyOf(command.StaffCode);
        var current = command.InspectorId == null ? null : all.SingleOrDefault(i => i.Id == command.InspectorId) ?? throw new HierarchyNotFoundException();

        if (all.Any(i => i.StaffCodeKey == key && i.Id != current?.Id))
            throw new ComplianceConflictException("An inspector with this staff code already exists in the store.", ErrorCodes.InspectorAlreadyRegistered);
        if (current == null && all.Count >= ChecklistInspector.MaxPerStore)
            throw new ComplianceConflictException($"A store can save at most {ChecklistInspector.MaxPerStore} inspectors.", ErrorCodes.InspectorLimitReached);

        // The first inspector is the default; marking one as default moves the flag away from the others.
        var makeDefault = command.IsDefault || (current == null && all.Count == 0);
        if (makeDefault) foreach (var other in all.Where(i => i.IsDefault && i.Id != current?.Id)) other.ClearDefault(now);

        ChecklistInspector inspector;
        if (current == null)
        {
            inspector = ChecklistInspector.Register(command.StoreId, command.StaffCode, command.FullName, command.JobTitle, makeDefault, now);
            repository.Add(inspector);
        }
        else
        {
            inspector = current;
            inspector.Revise(command.StaffCode, command.FullName, command.JobTitle, makeDefault, now);
        }
        await repository.Save(ct);
        audit?.Record(new AuditEvent(current == null ? AuditEventTypes.InspectorCreated : AuditEventTypes.InspectorUpdated, AuditCategories.Compliance,
            current == null ? $"Inspector {inspector.FullName} saved" : $"Inspector {inspector.FullName} updated",
            "Inspector", inspector.Id, inspector.FullName, null, command.StoreId));
        return Resource(inspector);
    }

    /// <summary>Removes a saved inspector. Past checklists keep the code and name they were signed with.</summary>
    public async Task Handle(DeleteChecklistInspectorCommand command, CancellationToken ct)
    {
        await stores.Profile(command.Actor, command.StoreId, ct);
        var inspector = await repository.FindInspector(command.StoreId, command.InspectorId, ct) ?? throw new HierarchyNotFoundException();
        repository.Remove(inspector);
        await repository.Save(ct);
        audit?.Record(new AuditEvent(AuditEventTypes.InspectorDeleted, AuditCategories.Compliance, $"Inspector {inspector.FullName} removed",
            "Inspector", inspector.Id, inspector.FullName, null, command.StoreId));
    }

    private static ChecklistInspectorResource Resource(ChecklistInspector i) =>
        new(i.Id, i.StoreId, i.StaffCode, i.FullName, i.JobTitle, i.IsDefault, i.CreatedAtUtc, i.UpdatedAtUtc);
}
