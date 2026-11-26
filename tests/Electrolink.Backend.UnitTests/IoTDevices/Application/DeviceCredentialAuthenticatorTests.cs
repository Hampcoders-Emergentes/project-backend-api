using Hampcoders.Electrolink.API.IoTDevices.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.IoTDevices.Interfaces.Events;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;

namespace Electrolink.Backend.UnitTests.IoTDevices.Application;

public class DeviceCredentialAuthenticatorTests
{
    private readonly Fake<IDeviceRepository> _devices = new();
    private readonly Fake<IPublisher> _publisher = new();

    private DeviceCredentialAuthenticator CreateSut() =>
        new(_devices.Object, _publisher.Object, NullLogger<DeviceCredentialAuthenticator>.Instance);

    private (Device Device, string Key) Registered()
    {
        var (device, key) = Device.Register(Ids.Actor, "store-1", "ESP32-0001", null, DateTime.UtcNow);
        _devices.Returns(nameof(IDeviceRepository.FindAsync), device);
        return (device, key);
    }

    [Fact]
    public async Task AuthenticateAsync_WithValidKey_ReturnsDeviceAndRecordsHeartbeat()
    {
        // Arrange
        var (device, key) = Registered();
        var sut = CreateSut();

        // Act
        var result = await sut.AuthenticateAsync(key, CancellationToken.None);

        // Assert
        Assert.Equal((device.Id, "store-1"), (result!.DeviceId, result.StoreId));
        Assert.Equal(DeviceConnectionState.Online, device.ConnectionState);
        Assert.Equal(1, _devices.CallCount(nameof(IDeviceRepository.Save)));
        Assert.IsType<DeviceCameOnline>(_publisher.CallsTo(nameof(IPublisher.Publish)).Single().Args[0]);
    }

    [Fact]
    public async Task AuthenticateAsync_WhenAlreadyOnlineAndRecentlySeen_DoesNotWriteAgain()
    {
        // Arrange
        var (device, key) = Registered();
        device.RecordHeartbeat(DateTime.UtcNow);
        var sut = CreateSut();

        // Act
        var result = await sut.AuthenticateAsync(key, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(0, _devices.CallCount(nameof(IDeviceRepository.Save)));
        Assert.Empty(_publisher.Calls);
    }

    [Fact]
    public async Task AuthenticateAsync_WithWrongSecret_ReturnsNull()
    {
        // Arrange
        var (device, _) = Registered();
        var sut = CreateSut();

        // Act
        var result = await sut.AuthenticateAsync(device.Id + ".wrong-secret", CancellationToken.None);

        // Assert
        Assert.Null(result);
        Assert.Equal(DeviceConnectionState.NeverSeen, device.ConnectionState);
    }

    [Fact]
    public async Task AuthenticateAsync_WhenDecommissioned_ReturnsNull()
    {
        // Arrange
        var (device, key) = Registered();
        device.Decommission(DateTime.UtcNow);
        var sut = CreateSut();

        // Act
        var result = await sut.AuthenticateAsync(key, CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task AuthenticateAsync_WithMalformedKey_DoesNotQueryRepository()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.AuthenticateAsync("not-a-device-key", CancellationToken.None);

        // Assert
        Assert.Null(result);
        Assert.Empty(_devices.Calls);
    }

    [Fact]
    public async Task AuthenticateAsync_WhenDeviceUnknown_ReturnsNull()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.AuthenticateAsync(DeviceKey.Issue("dev-0123456789abcdef0123456789abcdef").PlainKey, CancellationToken.None);

        // Assert
        Assert.Null(result);
    }
}
