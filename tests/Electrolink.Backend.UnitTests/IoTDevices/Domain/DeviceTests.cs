using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;

namespace Electrolink.Backend.UnitTests.IoTDevices.Domain;

public class DeviceTests
{
    private static readonly DateTime Now = new(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private static (Device Device, string Key) NewDevice() => Device.Register(Ids.Actor, "store-1", "ESP32-0001", "1.0.0", Now);

    [Fact]
    public void Register_CreatesActiveNeverSeenDeviceWithKeyForItsId()
    {
        // Act
        var (device, key) = NewDevice();

        // Assert
        Assert.True(Device.IsWellFormedId(device.Id));
        Assert.Equal((DeviceStatus.Active, DeviceConnectionState.NeverSeen), (device.Status, device.ConnectionState));
        Assert.True(DeviceKey.TryParse(key, out var id, out var secret));
        Assert.Equal(device.Id, id);
        Assert.True(DeviceKey.Matches(secret, device.KeyHash));
    }

    [Fact]
    public void KeepRecoverable_IsClearedByRotationAndDecommission()
    {
        // Arrange
        var (device, _) = NewDevice();
        device.KeepRecoverable("v1.sealed");
        Assert.Equal("v1.sealed", device.KeySecretProtected);

        // Act & Assert: a rotated key must not keep the old ciphertext
        device.RotateKey(Now);
        Assert.Null(device.KeySecretProtected);

        device.KeepRecoverable("v1.sealed");
        device.Decommission(Now);
        Assert.Null(device.KeySecretProtected);
        Assert.Throws<InvalidOperationException>(() => device.KeepRecoverable("v1.sealed"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    public void Register_WithInvalidSerial_ThrowsArgumentException(string serial)
    {
        // Act
        Action act = () => Device.Register(Ids.Actor, "store-1", serial, null, Now);

        // Assert
        Assert.Throws<ArgumentException>(act);
    }

    [Fact]
    public void Register_WithInvalidStore_ThrowsArgumentException()
    {
        // Act
        Action act = () => Device.Register(Ids.Actor, "property-1", "ESP32-0001", null, Now);

        // Assert
        Assert.Throws<ArgumentException>(act);
    }

    [Fact]
    public void RecordHeartbeat_FirstTime_ComesOnline()
    {
        // Arrange
        var (device, _) = NewDevice();

        // Act
        var cameOnline = device.RecordHeartbeat(Now);

        // Assert
        Assert.True(cameOnline);
        Assert.Equal((DeviceConnectionState.Online, Now), (device.ConnectionState, device.LastSeenAtUtc!.Value));
    }

    [Fact]
    public void RecordHeartbeat_WhenAlreadyOnline_DoesNotReportTransition()
    {
        // Arrange
        var (device, _) = NewDevice();
        device.RecordHeartbeat(Now);

        // Act
        var cameOnline = device.RecordHeartbeat(Now.AddSeconds(10));

        // Assert
        Assert.False(cameOnline);
        Assert.Equal(Now.AddSeconds(10), device.LastSeenAtUtc);
    }

    [Fact]
    public void NeedsHeartbeatWrite_WithinWriteInterval_IsFalse()
    {
        // Arrange
        var (device, _) = NewDevice();
        device.RecordHeartbeat(Now);

        // Act / Assert
        Assert.False(device.NeedsHeartbeatWrite(Now.AddSeconds(1)));
        Assert.True(device.NeedsHeartbeatWrite(Now + Device.HeartbeatWriteInterval));
    }

    [Fact]
    public void MarkOfflineIfSilent_AfterWindow_GoesOffline()
    {
        // Arrange
        var (device, _) = NewDevice();
        device.RecordHeartbeat(Now);

        // Act
        var wentOffline = device.MarkOfflineIfSilent(Now.AddSeconds(31), Window);

        // Assert
        Assert.True(wentOffline);
        Assert.Equal(DeviceConnectionState.Offline, device.ConnectionState);
    }

    [Fact]
    public void MarkOfflineIfSilent_WithinWindow_StaysOnline()
    {
        // Arrange
        var (device, _) = NewDevice();
        device.RecordHeartbeat(Now);

        // Act
        var wentOffline = device.MarkOfflineIfSilent(Now.AddSeconds(30), Window);

        // Assert
        Assert.False(wentOffline);
        Assert.Equal(DeviceConnectionState.Online, device.ConnectionState);
    }

    [Fact]
    public void MarkOfflineIfSilent_WhenNeverSeen_DoesNothing()
    {
        // Arrange
        var (device, _) = NewDevice();

        // Act
        var wentOffline = device.MarkOfflineIfSilent(Now.AddHours(1), Window);

        // Assert
        Assert.False(wentOffline);
        Assert.Equal(DeviceConnectionState.NeverSeen, device.ConnectionState);
    }

    [Fact]
    public void RotateKey_InvalidatesPreviousKey()
    {
        // Arrange
        var (device, oldKey) = NewDevice();
        DeviceKey.TryParse(oldKey, out _, out var oldSecret);

        // Act
        var newKey = device.RotateKey(Now.AddDays(1));

        // Assert
        DeviceKey.TryParse(newKey, out _, out var newSecret);
        Assert.False(DeviceKey.Matches(oldSecret, device.KeyHash));
        Assert.True(DeviceKey.Matches(newSecret, device.KeyHash));
    }

    [Fact]
    public void Decommission_BlocksHeartbeatsAndKeyRotation()
    {
        // Arrange
        var (device, _) = NewDevice();

        // Act
        device.Decommission(Now);

        // Assert
        Assert.False(device.IsActive);
        Assert.Throws<InvalidOperationException>(() => device.RecordHeartbeat(Now));
        Assert.Throws<InvalidOperationException>(() => device.RotateKey(Now));
    }
}
