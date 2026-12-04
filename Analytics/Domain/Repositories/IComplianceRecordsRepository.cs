using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;

namespace Hampcoders.Electrolink.API.Analytics.Domain.Repositories;

/// <summary>Weekly safety checklists and generated OHS reports; callers authorize the store first.</summary>
public interface IComplianceRecordsRepository
{
    void Add(WeeklySafetyChecklist checklist);
    Task<WeeklySafetyChecklist?> FindChecklist(string storeId, string checklistId, CancellationToken ct);
    /// <summary>Newest week first; optional filters.</summary>
    Task<int> CountChecklists(string storeId, string? status, DateOnly? fromWeek, DateOnly? toWeek, CancellationToken ct);
    Task<List<WeeklySafetyChecklist>> ListChecklists(string storeId, string? status, DateOnly? fromWeek, DateOnly? toWeek, int skip, int take, CancellationToken ct);

    void Add(ChecklistInspector inspector);
    Task<ChecklistInspector?> FindInspector(string storeId, string inspectorId, CancellationToken ct);
    /// <summary>All inspectors of the store (tracked), default first, then by name.</summary>
    Task<List<ChecklistInspector>> ListInspectors(string storeId, CancellationToken ct);
    void Remove(ChecklistInspector inspector);

    void Add(OhsReport report);
    Task<OhsReport?> FindReport(string storeId, string reportId, CancellationToken ct);
    /// <summary>Report metadata only (no file content), newest first.</summary>
    Task<List<OhsReport>> ListReports(string storeId, int take, CancellationToken ct);

    Task Save(CancellationToken ct);
}
