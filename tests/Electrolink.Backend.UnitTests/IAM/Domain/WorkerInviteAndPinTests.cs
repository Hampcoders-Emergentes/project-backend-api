using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.IAM.Domain;

public sealed class WorkerInviteAndPinTests
{
    [Theory]
    [InlineData("4826")]
    public void A_four_digit_pin_is_accepted(string pin) => WorkerCredential.ValidatePin(pin);

    [Theory]
    [InlineData("123")]
    [InlineData("48261")]
    [InlineData("482615")]
    [InlineData("٤٨٢٦")]
    [InlineData("48a6")]
    [InlineData("1111")]
    [InlineData("4321")]
    [InlineData("1234")]
    [InlineData("")]
    [InlineData(null)]
    public void Malformed_or_guessable_pins_are_rejected(string? pin) => Assert.Throws<ArgumentException>(() => WorkerCredential.ValidatePin(pin));

    [Fact]
    public void Issued_invite_has_a_readable_code_a_qr_payload_and_expires()
    {
        var now = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var invite = StoreWorkerInvite.Issue("store-1", "us-1", now, TimeSpan.FromDays(7));

        Assert.Matches(@"^EL-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", invite.Code);
        Assert.Equal($"electrolink://join?code={invite.Code}", invite.QrPayload);
        Assert.True(invite.IsActive(now.AddDays(6)));
        Assert.False(invite.IsActive(now.AddDays(7)));
        invite.Revoke(now);
        Assert.False(invite.IsActive(now));
    }

    [Theory]
    [InlineData("  el-ab23-cd45 ", "EL-AB23-CD45")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("EL-AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", null)]
    public void Codes_are_trimmed_and_upper_cased(string raw, string? expected) => Assert.Equal(expected, StoreWorkerInvite.NormalizeCode(raw));
}
