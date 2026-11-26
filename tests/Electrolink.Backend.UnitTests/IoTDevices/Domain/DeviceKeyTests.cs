using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;

namespace Electrolink.Backend.UnitTests.IoTDevices.Domain;

public class DeviceKeyTests
{
    private const string DeviceId = "dev-0123456789abcdef0123456789abcdef";

    [Fact]
    public void Issue_ReturnsKeyPrefixedWithDeviceIdAndMatchingHash()
    {
        // Act
        var (plain, hash) = DeviceKey.Issue(DeviceId);

        // Assert
        Assert.True(DeviceKey.TryParse(plain, out var id, out var secret));
        Assert.Equal(DeviceId, id);
        Assert.True(DeviceKey.Matches(secret, hash));
        Assert.Equal(64, hash.Length);
    }

    [Fact]
    public void Issue_GeneratesDifferentSecretsEachTime()
    {
        // Act
        var first = DeviceKey.Issue(DeviceId).PlainKey;
        var second = DeviceKey.Issue(DeviceId).PlainKey;

        // Assert
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Matches_WithWrongSecret_ReturnsFalse()
    {
        // Arrange
        var (_, hash) = DeviceKey.Issue(DeviceId);

        // Act
        var result = DeviceKey.Matches("not-the-secret", hash);

        // Assert
        Assert.False(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-dot-here")]
    [InlineData(".secret")]
    [InlineData("dev-0123456789abcdef0123456789abcdef.")]
    [InlineData("device-1.secret")]
    [InlineData("dev-not-a-guid.secret")]
    public void TryParse_WithMalformedKey_ReturnsFalse(string? presented)
    {
        // Act
        var result = DeviceKey.TryParse(presented, out _, out _);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void Matches_WithMalformedStoredHash_ReturnsFalse()
    {
        // Act
        var result = DeviceKey.Matches("secret", "not-hex");

        // Assert
        Assert.False(result);
    }
}
