namespace Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;

/// <summary>Record of an automated finding already announced, so each finding is emitted once per period.</summary>
public sealed class EvaluationNotice
{
    public const string Budget = "BUDGET";
    public const string OffHours = "OFF_HOURS";
    public const string Maintenance = "MAINTENANCE";

    public string Id { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string Kind { get; private set; } = null!;
    public string Key { get; private set; } = null!;
    public DateTime EmittedAtUtc { get; private set; }
    private EvaluationNotice() { }

    public static EvaluationNotice Record(string storeId, string kind, string key, DateTime nowUtc) =>
        new() { Id = "notice-" + Guid.NewGuid().ToString("N"), StoreId = storeId, Kind = kind, Key = key, EmittedAtUtc = nowUtc };
}

public interface IEvaluationNoticeRepository
{
    Task<bool> Exists(string storeId, string kind, string key, CancellationToken ct);
    void Add(EvaluationNotice notice);
    Task Save(CancellationToken ct);
}
