using System.Buffers.Text;
using System.Text;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.AlertManagement.Application;

public class AlertCursorTests
{
    private static readonly UserId Owner = UserId.From("us-owner");
    private static readonly StoreAlertScope Store = new(Owner, "store-1");
    private static readonly DateTime At = new DateTime(2026, 11, 30, 21, 0, 0, DateTimeKind.Utc).AddTicks(1230);

    private static string Raw(string json) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Round_trips_snapshot_position_and_filter()
    {
        var scope = Store with { EquipmentId = "eq-1" };
        var cursor = new AlertCursor(98765, new ActiveAlertPosition(1, At, "alert-abc"), "store-1", "eq-1");

        var decoded = AlertCursor.Decode(cursor.Encode(), scope);

        Assert.Equal(cursor, decoded);
        Assert.Equal(DateTimeKind.Utc, decoded.After.CreatedAtUtc.Kind);
        Assert.DoesNotContain('+', cursor.Encode());
        Assert.DoesNotContain('/', cursor.Encode());
    }

    [Theory]
    [InlineData("not base64 !!")]
    [InlineData("")]
    public void Rejects_malformed_text(string cursor) => Assert.Throws<ArgumentException>(() => AlertCursor.Decode(cursor, Store));

    [Theory]
    [InlineData("{\"v\":1,\"s\":5")]                                                                   // truncated JSON
    [InlineData("{\"v\":2,\"s\":5,\"r\":0,\"t\":638672345678901234,\"i\":\"alert-a\",\"st\":\"store-1\",\"eq\":null}")] // unknown version
    [InlineData("{\"v\":1,\"s\":-1,\"r\":0,\"t\":638672345678901234,\"i\":\"alert-a\",\"st\":\"store-1\",\"eq\":null}")] // negative snapshot
    [InlineData("{\"v\":1,\"s\":5,\"r\":2,\"t\":638672345678901234,\"i\":\"alert-a\",\"st\":\"store-1\",\"eq\":null}")]  // rank
    [InlineData("{\"v\":1,\"s\":5,\"r\":0,\"t\":0,\"i\":\"alert-a\",\"st\":\"store-1\",\"eq\":null}")]                   // ticks
    [InlineData("{\"v\":1,\"s\":5,\"r\":0,\"t\":9999999999999999999,\"i\":\"alert-a\",\"st\":\"store-1\",\"eq\":null}")] // ticks overflow
    [InlineData("{\"v\":1,\"s\":5,\"r\":0,\"t\":638672345678901234,\"i\":\"\",\"st\":\"store-1\",\"eq\":null}")]          // empty id
    public void Rejects_invalid_content(string json) => Assert.Throws<ArgumentException>(() => AlertCursor.Decode(Raw(json), Store));

    [Fact]
    public void Rejects_a_cursor_of_another_store_or_equipment_filter()
    {
        var encoded = new AlertCursor(5, new ActiveAlertPosition(0, At, "alert-a"), "store-1", null).Encode();
        Assert.Throws<ArgumentException>(() => AlertCursor.Decode(encoded, new StoreAlertScope(Owner, "store-2")));
        Assert.Throws<ArgumentException>(() => AlertCursor.Decode(encoded, Store with { EquipmentId = "eq-1" }));
        Assert.Equal(5, AlertCursor.Decode(encoded, Store).SnapshotSequence);
    }

    [Fact]
    public void Rejects_an_oversized_cursor() =>
        Assert.Throws<ArgumentException>(() => AlertCursor.Decode(new string('a', 600), Store));
}
