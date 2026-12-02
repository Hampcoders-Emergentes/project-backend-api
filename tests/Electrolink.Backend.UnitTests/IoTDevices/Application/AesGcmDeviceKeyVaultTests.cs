using System.Security.Cryptography;
using Hampcoders.Electrolink.API.IoTDevices.Application;
using Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Electrolink.Backend.UnitTests.IoTDevices.Application;

public class AesGcmDeviceKeyVaultTests
{
    private const string DeviceId = "dev-0123456789abcdef0123456789abcdef";
    private const string OtherDeviceId = "dev-fedcba9876543210fedcba9876543210";

    private static AesGcmDeviceKeyVault Vault(string? key) =>
        new(Options.Create(new IoTDeviceSettings { KeyEncryptionKey = key }), NullLogger<AesGcmDeviceKeyVault>.Instance);

    private static string NewMasterKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void Unprotect_ReturnsTheSecretThatWasProtected()
    {
        // Arrange
        var vault = Vault(NewMasterKey());

        // Act
        var sealedSecret = vault.Protect(DeviceId, "s3cret-value");

        // Assert
        Assert.DoesNotContain("s3cret-value", sealedSecret, StringComparison.Ordinal);
        Assert.Equal("s3cret-value", vault.Unprotect(DeviceId, sealedSecret));
    }

    [Fact]
    public void Protect_UsesAFreshNonceEachTime()
    {
        // Arrange
        var vault = Vault(NewMasterKey());

        // Act & Assert
        Assert.NotEqual(vault.Protect(DeviceId, "same"), vault.Protect(DeviceId, "same"));
    }

    [Fact]
    public void Unprotect_ForAnotherDevice_ReturnsNull()
    {
        // Arrange
        var vault = Vault(NewMasterKey());
        var sealedSecret = vault.Protect(DeviceId, "s3cret-value");

        // Act & Assert
        Assert.Null(vault.Unprotect(OtherDeviceId, sealedSecret));
    }

    [Fact]
    public void Unprotect_WithAnotherMasterKey_ReturnsNull()
    {
        // Arrange
        var sealedSecret = Vault(NewMasterKey()).Protect(DeviceId, "s3cret-value");

        // Act & Assert
        Assert.Null(Vault(NewMasterKey()).Unprotect(DeviceId, sealedSecret));
    }

    [Theory]
    [InlineData("")]
    [InlineData("v1.")]
    [InlineData("v1.not-base64!")]
    [InlineData("v2.AAAA")]
    public void Unprotect_WithMalformedValue_ReturnsNull(string value)
    {
        // Act & Assert
        Assert.Null(Vault(NewMasterKey()).Unprotect(DeviceId, value));
    }

    [Fact]
    public void Unprotect_WithTamperedCiphertext_ReturnsNull()
    {
        // Arrange
        var vault = Vault(NewMasterKey());
        var bytes = Convert.FromBase64String(vault.Protect(DeviceId, "s3cret-value")[3..]);
        bytes[^1] ^= 0x01;

        // Act & Assert
        Assert.Null(vault.Unprotect(DeviceId, "v1." + Convert.ToBase64String(bytes)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-base64!")]
    [InlineData("AAAA")]
    public void WithoutAValidMasterKey_IsUnavailableAndRefusesToProtect(string? key)
    {
        // Arrange
        var vault = Vault(key);

        // Act & Assert
        Assert.False(vault.IsAvailable);
        Assert.Throws<InvalidOperationException>(() => vault.Protect(DeviceId, "s3cret-value"));
        Assert.Null(vault.Unprotect(DeviceId, "v1.AAAA"));
    }
}
