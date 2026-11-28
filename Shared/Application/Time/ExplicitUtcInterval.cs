using System.Globalization;
using System.Text.RegularExpressions;
namespace Hampcoders.Electrolink.API.Shared.Application.Time;

// HTTP interval convention shared by sample and alert histories: UTC, microseconds, at most 31 days by default.
public sealed record ExplicitUtcInterval(DateTime FromUtc, DateTime ToUtc)
{
    public static ExplicitUtcInterval Parse(string? from, string? to) => Parse(from, to, 31);

    /// <summary>Same convention with a different maximum length (e.g. a regulatory dossier covering a year).</summary>
    public static ExplicitUtcInterval Parse(string? from, string? to, int maxDays)
    {
        var start = Timestamp(from); var end = Timestamp(to);
        if (start >= end || end - start > TimeSpan.FromDays(maxDays))
            throw new ArgumentException($"from must precede to; interval must not exceed {maxDays} days.");
        return new(start, end);
    }
    private static DateTime Timestamp(string? value)
    {
        if (value == null || value.Length > 40 || !Regex.IsMatch(value,
            @"\A\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50)))
            throw new ArgumentException("from and to require an ISO timestamp with explicit offset and at most 7 fractional digits.");
        var text = value.EndsWith('Z') ? value[..^1] + "+00:00" : value;
        if (!DateTimeOffset.TryParseExact(text, ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            throw new ArgumentException("Invalid from or to timestamp.");
        // Server timestamps carry 7 digits (.NET ticks) and can be echoed back as they are; storage keeps microseconds.
        var utc = parsed.UtcDateTime;
        return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }
}
