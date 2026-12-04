using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;
using Hampcoders.Electrolink.API.Analytics.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;

public sealed record ChecklistItemInput(string Code, string Result, string? Notes);
/// <param name="InspectorId">Saved inspector to record. Alternative to <c>InspectorStaffId</c> + <c>InspectorName</c>; when none is sent the store's
/// default inspector is used (a draft being revised keeps its current inspector).</param>
public sealed record SaveWeeklyChecklistCommand(UserId Actor, string StoreId, string? ChecklistId, string? InspectorId, string? InspectorStaffId, string? InspectorName,
    DateOnly? WeekOf, IReadOnlyList<ChecklistItemInput> Items, string? Observations, bool Submit);
public sealed record ListWeeklyChecklistsQuery(UserId Actor, string StoreId, string? Status, DateOnly? FromWeek, DateOnly? ToWeek, int Page, int PageSize);

/// <param name="Status">DRAFT or SUBMITTED. A submission with missing fields is saved as DRAFT.</param>
/// <param name="MissingFields">Unanswered item codes and "CODE.notes" for failed items without notes; empty when complete.</param>
/// <param name="SubmissionRequested">The request asked to submit; with Status DRAFT it means the submission was incomplete.</param>
public sealed record WeeklySafetyChecklistResource(string Id, string StoreId, string InspectorStaffId, string InspectorName, DateOnly WeekStartDate,
    string Week, string Status, double Score, string? Observations, IReadOnlyList<ChecklistItem> Items, DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc, DateTime? SubmittedAtUtc, IReadOnlyList<string> MissingFields, bool SubmissionRequested = false);
public sealed record ChecklistTemplateResource(IReadOnlyList<ChecklistItemDefinition> Items, IReadOnlyList<string> Results);

/// <summary>The record conflicts with an existing one (submitted checklist, duplicate inspector...). <c>ErrorCode</c> is null for the generic conflict.</summary>
public sealed class ComplianceConflictException(string message, string? errorCode = null) : Exception(message)
{
    public string? ErrorCode { get; } = errorCode;
}

/// <summary>Weekly electrical safety checklists of a store.</summary>
public sealed class SafetyChecklistService(ComplianceStoreProfiles stores, IComplianceRecordsRepository repository,
    IAuditTrail? audit = null)
{
    public static ChecklistTemplateResource Template() => new(SafetyChecklistCatalog.Items, ChecklistItemResult.All);

    /// <summary>Creates a checklist (draft or submitted) or, with <c>ChecklistId</c>, revises a draft.</summary>
    public async Task<WeeklySafetyChecklistResource> Handle(SaveWeeklyChecklistCommand command, CancellationToken ct)
    {
        await stores.Profile(command.Actor, command.StoreId, ct);
        var now = DateTime.UtcNow;
        var inspector = await ResolveInspector(command, ct);
        var items = (command.Items ?? []).Select(i => new ChecklistItem(i.Code, "", i.Result, i.Notes)).ToList();
        WeeklySafetyChecklist checklist;
        if (command.ChecklistId == null)
        {
            inspector ??= await DefaultInspector(command.StoreId, ct)
                ?? throw new ArgumentException("An inspector is required: send inspectorId, or inspectorStaffId and inspectorName, or save a default inspector.");
            checklist = WeeklySafetyChecklist.Start(command.StoreId, inspector.Value.StaffId, inspector.Value.Name,
                command.WeekOf ?? DateOnly.FromDateTime(now), items, command.Observations, command.Submit, command.Actor.Value, now);
            repository.Add(checklist);
        }
        else
        {
            checklist = await repository.FindChecklist(command.StoreId, command.ChecklistId, ct) ?? throw new HierarchyNotFoundException();
            try { checklist.Revise(inspector?.StaffId ?? checklist.InspectorStaffId, inspector?.Name ?? checklist.InspectorName, items, command.Observations, command.Submit, now); }
            catch (ChecklistLockedException e) { throw new ComplianceConflictException(e.Message); }
        }
        await repository.Save(ct);
        var submitted = checklist.Status == ChecklistStatus.Submitted;
        audit?.Record(new AuditEvent(submitted ? AuditEventTypes.ComplianceSubmitted : AuditEventTypes.ChecklistDraftSaved,
            AuditCategories.Compliance,
            submitted
                ? $"Safety checklist {checklist.WeekLabel} submitted by {checklist.InspectorName} (score {checklist.Score:0.#})"
                : $"Safety checklist {checklist.WeekLabel} saved as draft ({checklist.MissingFields.Count} missing fields)",
            "Checklist", checklist.Id, checklist.WeekLabel, null, command.StoreId));
        return Resource(checklist) with { SubmissionRequested = command.Submit };
    }

    /// <summary>The inspector named by the request, or null when it names none.</summary>
    private async Task<(string StaffId, string Name)?> ResolveInspector(SaveWeeklyChecklistCommand command, CancellationToken ct)
    {
        var hasStaffId = !string.IsNullOrWhiteSpace(command.InspectorStaffId);
        var hasName = !string.IsNullOrWhiteSpace(command.InspectorName);
        if (command.InspectorId != null)
        {
            if (hasStaffId || hasName) throw new ArgumentException("Send either inspectorId or inspectorStaffId with inspectorName, not both.");
            var saved = await repository.FindInspector(command.StoreId, command.InspectorId, ct) ?? throw new HierarchyNotFoundException();
            return (saved.StaffCode, saved.FullName);
        }
        if (hasStaffId != hasName) throw new ArgumentException("inspectorStaffId and inspectorName must be sent together.");
        return hasStaffId ? (command.InspectorStaffId!, command.InspectorName!) : null;
    }

    private async Task<(string StaffId, string Name)?> DefaultInspector(string storeId, CancellationToken ct)
    {
        var inspector = (await repository.ListInspectors(storeId, ct)).FirstOrDefault(i => i.IsDefault);
        return inspector == null ? null : (inspector.StaffCode, inspector.FullName);
    }

    public async Task<PagedResult<WeeklySafetyChecklistResource>> Handle(ListWeeklyChecklistsQuery query, CancellationToken ct)
    {
        await stores.Profile(query.Actor, query.StoreId, ct);
        var status = query.Status?.Trim().ToUpperInvariant();
        if (status != null && !ChecklistStatus.All.Contains(status)) throw new ArgumentException("status must be DRAFT or SUBMITTED.");
        if (query.Page < 1 || query.PageSize is < 1 or > 100 || (long)(query.Page - 1) * query.PageSize > int.MaxValue)
            throw new ArgumentException("page must be positive; pageSize must be between 1 and 100.");
        var total = await repository.CountChecklists(query.StoreId, status, query.FromWeek, query.ToWeek, ct);
        var rows = await repository.ListChecklists(query.StoreId, status, query.FromWeek, query.ToWeek, (query.Page - 1) * query.PageSize,
            query.PageSize, ct);
        return PagedResult<WeeklySafetyChecklistResource>.Of(rows.Select(Resource).ToList(), query.Page, query.PageSize, total);
    }

    internal static WeeklySafetyChecklistResource Resource(WeeklySafetyChecklist c) => new(c.Id, c.StoreId, c.InspectorStaffId, c.InspectorName,
        c.WeekStartDate, c.WeekLabel, c.Status, c.Score, c.Observations, c.Items, c.CreatedAtUtc, c.UpdatedAtUtc, c.SubmittedAtUtc,
        c.Status == ChecklistStatus.Submitted ? [] : c.MissingFields);
}
