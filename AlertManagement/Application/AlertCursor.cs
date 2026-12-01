using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.AlertManagement.Domain;

namespace Hampcoders.Electrolink.API.AlertManagement.Application;

/// <summary>
///     Opaque continuation token of GET .../alerts/active: the snapshot the first page was cut at, the position of the last item
///     returned and the filter it belongs to. Base64Url of a compact JSON document. It is not signed: it grants nothing (store
///     access is checked on every call) and is only validated for shape, ranges and binding to the request's store and equipment.
/// </summary>
public sealed record AlertCursor(long SnapshotSequence, ActiveAlertPosition After, string StoreId, string? EquipmentId)
{
    public const int Version = 1;
    private const int MaxEncodedLength = 512;
    private const int MaxIdLength = 70;
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>Cursor that continues after <paramref name="last"/> within the snapshot.</summary>
    public static AlertCursor Continuing(long snapshotSequence, StoreAlertScope scope, Alert last) =>
        new(snapshotSequence, ActiveAlertPosition.Of(last), scope.StoreId, scope.EquipmentId);

    public string Encode() =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new Payload(Version, SnapshotSequence, After.SeverityRank,
            After.CreatedAtUtc.Ticks, After.AlertId, StoreId, EquipmentId), Json));

    /// <summary>Parses and validates a cursor for the request's scope.</summary>
    /// <exception cref="ArgumentException">Malformed, unknown version, out of range, or issued for another store or equipment filter.</exception>
    public static AlertCursor Decode(string cursor, StoreAlertScope scope)
    {
        if (string.IsNullOrWhiteSpace(cursor) || cursor.Length > MaxEncodedLength) throw Invalid();
        Payload? payload;
        try { payload = JsonSerializer.Deserialize<Payload>(Base64Url.DecodeFromChars(cursor.Trim()), Json); }
        catch (Exception e) when (e is FormatException or JsonException) { throw Invalid(); }
        if (payload is not { V: Version } p || p.S < 0 || p.R is not (0 or 1)
            || p.T <= 0 || p.T > DateTime.MaxValue.Ticks
            || string.IsNullOrEmpty(p.I) || p.I.Length > MaxIdLength || string.IsNullOrEmpty(p.St))
            throw Invalid();
        if (!string.Equals(p.St, scope.StoreId, StringComparison.Ordinal) || !string.Equals(p.Eq, scope.EquipmentId, StringComparison.Ordinal))
            throw new ArgumentException("cursor belongs to another store or equipment filter. Start again without a cursor.");
        return new(p.S, new ActiveAlertPosition(p.R, new DateTime(p.T, DateTimeKind.Utc), p.I), p.St, p.Eq);
    }

    private static ArgumentException Invalid() =>
        new("cursor is not valid. Use the nextCursor of the previous page, or start again without a cursor.");

    private sealed record Payload(
        [property: JsonPropertyName("v")] int V,
        [property: JsonPropertyName("s")] long S,
        [property: JsonPropertyName("r")] int R,
        [property: JsonPropertyName("t")] long T,
        [property: JsonPropertyName("i")] string? I,
        [property: JsonPropertyName("st")] string? St,
        [property: JsonPropertyName("eq")] string? Eq);
}
