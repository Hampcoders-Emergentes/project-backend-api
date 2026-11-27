using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;
using Hampcoders.Electrolink.API.Analytics.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Analytics.Application.Internal.QueryServices;

public sealed record GetComplianceScoreQuery(UserId Actor, string StoreId);
public sealed record GenerateOhsReportCommand(UserId Actor, string StoreId, DateTime FromUtc, DateTime ToUtc);
public sealed record GetOhsReportFileQuery(UserId Actor, string StoreId, string ReportId);
public sealed record ListOhsReportsQuery(UserId Actor, string StoreId);

public sealed record ChecklistWeekResource(DateOnly WeekStartDate, double? BestSubmittedScore);
public sealed record ComplianceScoreResource(string StoreId, double Score, string Grade, IReadOnlyList<ComplianceComponent> Components,
    IReadOnlyList<ChecklistWeekResource> ChecklistWeeks, DateTime AlarmWindowFromUtc, DateTime EvaluatedAtUtc);

public sealed record OhsReportMetadata(string ReportId, string StoreId, string FileName, string ContentType, long SizeBytes, DateTime FromUtc,
    DateTime ToUtc, DateTime GeneratedAtUtc, double ComplianceScore, bool IsSigned);

/// <summary>Compliance score (US33) and the official, signed OHS dossier (US30, TS04) of a store.</summary>
public sealed class ComplianceAssessmentService(ComplianceStoreProfiles stores, IComplianceRecordsRepository repository, IComplianceAlertPort alerts,
    ICertificateStatusPort certificates, IComplianceSignaturePort signatures, IOhsReportGenerator generator,
    IWebhookEventPublisher webhooks)
{
    public const int ChecklistWeeksEvaluated = 4;
    public static readonly TimeSpan AlarmWindow = TimeSpan.FromDays(90);

    public async Task<ComplianceScoreResource> Handle(GetComplianceScoreQuery query, CancellationToken ct)
    {
        var profile = await stores.Profile(query.Actor, query.StoreId, ct);
        var now = DateTime.UtcNow;
        var (score, weeks) = await Score(profile, now, ct);
        return new(query.StoreId, score.Score, score.Grade, score.Components, weeks, now - AlarmWindow, now);
    }

    /// <summary>Builds and stores the dossier for [from, to) (at most 366 days).</summary>
    public async Task<OhsReportMetadata> Handle(GenerateOhsReportCommand command, CancellationToken ct)
    {
        if (command.ToUtc <= command.FromUtc || command.ToUtc - command.FromUtc > TimeSpan.FromDays(366))
            throw new ArgumentException("from must precede to; the period must not exceed 366 days.");
        var profile = await stores.Profile(command.Actor, command.StoreId, ct);
        var now = DateTime.UtcNow;
        var (score, _) = await Score(profile, now, ct);
        var checklists = await repository.ListChecklists(command.StoreId, null, DateOnly.FromDateTime(command.FromUtc).AddDays(-6),
            DateOnly.FromDateTime(command.ToUtc), 0, 200, ct);
        var history = await alerts.History(command.StoreId, command.FromUtc, command.ToUtc, criticalOnly: false, ct);
        var latest = await certificates.LatestByEquipment(command.StoreId, now, ct);
        var certificateLines = profile.Equipment.Select(e => latest.TryGetValue(e.EquipmentId, out var c)
            ? new OhsCertificateLine(e.Name, e.AreaName, c.CertificationNumber, c.TechnicianName, c.IssuedAtUtc, c.ExpiresAtUtc, c.Urgency)
            : new OhsCertificateLine(e.Name, e.AreaName, null, null, null, null, "NO_CERTIFICATE")).ToList();
        var signature = await signatures.LatestSignature(command.StoreId, ct);
        var data = new OhsReportData(profile, command.FromUtc, command.ToUtc, now, command.Actor.Value, score,
            checklists.OrderBy(c => c.WeekStartDate).ToList(), certificateLines,
            history.Where(a => a.ResolvedAtUtc != null).OrderBy(a => a.CreatedAtUtc).ToList(),
            history.Count(a => a.Severity == "CRITICAL" && a.ResolvedAtUtc == null),
            signature?.Signature);
        var file = generator.Generate(data);
        var report = OhsReport.Create(command.StoreId, command.Actor.Value, file.FileName, file.ContentType, file.Content, command.FromUtc,
            command.ToUtc, score.Score, signature?.SignatureId, now);
        repository.Add(report);
        webhooks.Enqueue(WebhookEvents.OhsReportGenerated, command.StoreId, new
        {
            reportId = report.Id, storeId = command.StoreId, fromUtc = command.FromUtc, toUtc = command.ToUtc, complianceScore = score.Score,
            grade = score.Grade, isSigned = signature != null, generatedByUserId = command.Actor.Value, generatedAtUtc = now
        });
        await repository.Save(ct);
        return Metadata(report);
    }

    public async Task<OhsReport> Handle(GetOhsReportFileQuery query, CancellationToken ct)
    {
        await stores.Profile(query.Actor, query.StoreId, ct);
        return await repository.FindReport(query.StoreId, query.ReportId, ct) ?? throw new HierarchyNotFoundException();
    }

    public async Task<IReadOnlyList<OhsReportMetadata>> Handle(ListOhsReportsQuery query, CancellationToken ct)
    {
        await stores.Profile(query.Actor, query.StoreId, ct);
        return (await repository.ListReports(query.StoreId, 100, ct)).Select(Metadata).ToList();
    }

    private async Task<(ComplianceScore Score, IReadOnlyList<ChecklistWeekResource> Weeks)> Score(ComplianceStoreProfile profile, DateTime now, CancellationToken ct)
    {
        // The last completed weeks: the current week is still in progress.
        var currentWeek = WeeklySafetyChecklist.WeekStart(DateOnly.FromDateTime(now));
        var weekStarts = Enumerable.Range(1, ChecklistWeeksEvaluated).Select(k => currentWeek.AddDays(-7 * k)).OrderBy(d => d).ToList();
        var submitted = await repository.ListChecklists(profile.StoreId, ChecklistStatus.Submitted, weekStarts[0], weekStarts[^1], 0, 500, ct);
        var weeks = weekStarts.Select(w => new ChecklistWeekResource(w,
            submitted.Where(c => c.WeekStartDate == w).Select(c => (double?)c.Score).DefaultIfEmpty(null).Max())).ToList();

        var latest = await certificates.LatestByEquipment(profile.StoreId, now, ct);
        var certified = profile.Equipment.Count(e => latest.TryGetValue(e.EquipmentId, out var c) && c.IsValid);

        var critical = await alerts.History(profile.StoreId, now - AlarmWindow, now, criticalOnly: true, ct);
        var score = ComplianceScorePolicy.Evaluate(new ComplianceInputs(weeks.Select(w => w.BestSubmittedScore).ToList(), profile.Equipment.Count,
            certified, critical.Count, critical.Count(a => a.ResolvedAtUtc != null)));
        return (score, weeks);
    }


    private static OhsReportMetadata Metadata(OhsReport r) => new(r.Id, r.StoreId, r.FileName, r.ContentType, r.SizeBytes, r.FromUtc, r.ToUtc,
        r.GeneratedAtUtc, r.ComplianceScore, r.SignatureId != null);
}
