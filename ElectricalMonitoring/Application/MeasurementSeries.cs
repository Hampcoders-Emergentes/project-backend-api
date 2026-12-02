using Hampcoders.Electrolink.API.Shared.Application.Time;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Application;

/// <summary>
///     Downsampled history for charts: the range split into at most <see cref="MaxBuckets"/> equal time buckets, each
///     aggregated in the database so the client never pages through raw readings. Up to a year, explicit offsets only.
/// </summary>
public sealed record MeasurementSeriesQuery
{
    public const int MaxDays = 366;
    public const int DefaultBuckets = 120;
    public const int MaxBuckets = 500;

    public DateTime FromUtc { get; }
    public DateTime ToUtc { get; }
    public int BucketSeconds { get; }

    private MeasurementSeriesQuery(DateTime from, DateTime to, int bucketSeconds)
    { FromUtc = from; ToUtc = to; BucketSeconds = bucketSeconds; }

    public static MeasurementSeriesQuery Parse(string? from, string? to, int? buckets)
    {
        var interval = ExplicitUtcInterval.Parse(from, to, MaxDays);
        var count = buckets ?? DefaultBuckets;
        if (count is < 1 or > MaxBuckets) throw new ArgumentException($"buckets must be between 1 and {MaxBuckets}.");
        var seconds = (int)Math.Max(1, Math.Ceiling((interval.ToUtc - interval.FromUtc).TotalSeconds / count));
        return new(interval.FromUtc, interval.ToUtc, seconds);
    }
}

public sealed record SeriesStat(float Avg, float Min, float Max);

/// <param name="StartUtc">Inclusive start of the bucket; it ends <c>bucketSeconds</c> later.</param>
/// <param name="AnomalyType">One anomaly type seen in the bucket; null when none.</param>
public sealed record MeasurementSeriesBucketResource(DateTime StartUtc, DateTime LastCapturedAtUtc, int Count, int AnomalyCount,
    string? AnomalyType, SeriesStat Voltage, SeriesStat Current, SeriesStat PowerFactor, SeriesStat Frequency,
    SeriesStat? TemperatureCelsius);

/// <summary>Only buckets that contain readings are returned: gaps are real gaps, never interpolated.</summary>
public sealed record MeasurementSeriesResource(DateTime FromUtc, DateTime ToUtc, int BucketSeconds, int TotalReadings,
    IReadOnlyList<MeasurementSeriesBucketResource> Buckets);
