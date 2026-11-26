using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IoTDevices.Application;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.IoTDevices.Interfaces.Events;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Electrolink.Backend.UnitTests.IoTDevices.Application;

public class DeviceConnectivitySweepTests
{
    private static readonly DateTime Now = new(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
    private readonly Fake<IDeviceRepository> _devices = new();
    private readonly Fake<IPublisher> _publisher = new();

    private DeviceConnectivitySweep CreateSut() => new(_devices.Object, _publisher.Object,
        Options.Create(new IoTDeviceSettings { OfflineAfterSeconds = 30 }), NullLogger<DeviceConnectivitySweep>.Instance);

    private static Device OnlineDevice(DateTime lastSeen)
    {
        var (device, _) = Device.Register(Ids.Actor, "store-1", "ESP32-" + Guid.NewGuid().ToString("N")[..8], null, lastSeen);
        device.RecordHeartbeat(lastSeen);
        return device;
    }

    [Fact]
    public async Task Run_WithSilentDevice_MarksItOfflineAndPublishesAfterSaving()
    {
        // Arrange
        var silent = OnlineDevice(Now.AddSeconds(-45));
        _devices.Returns(nameof(IDeviceRepository.SilentOnlineAsync), new List<Device> { silent });
        var sut = CreateSut();

        // Act
        var count = await sut.Run(Now, CancellationToken.None);

        // Assert
        Assert.Equal(1, count);
        Assert.Equal(DeviceConnectionState.Offline, silent.ConnectionState);
        var published = Assert.IsType<DeviceWentOffline>(_publisher.CallsTo(nameof(IPublisher.Publish)).Single().Args[0]);
        Assert.Equal((silent.Id, "store-1", Now.AddSeconds(-45)), (published.DeviceId, published.StoreId, published.LastSeenAtUtc));
        Assert.Equal(1, _devices.CallCount(nameof(IDeviceRepository.Save)));
    }

    [Fact]
    public async Task Run_UsesConfiguredWindowAsCutoff()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await sut.Run(Now, CancellationToken.None);

        // Assert
        var call = _devices.CallsTo(nameof(IDeviceRepository.SilentOnlineAsync)).Single();
        Assert.Equal(Now.AddSeconds(-30), call.Arg<DateTime>());
    }

    [Fact]
    public async Task Run_WithoutSilentDevices_DoesNotSaveOrPublish()
    {
        // Arrange
        _devices.Returns(nameof(IDeviceRepository.SilentOnlineAsync), new List<Device>());
        var sut = CreateSut();

        // Act
        var count = await sut.Run(Now, CancellationToken.None);

        // Assert
        Assert.Equal(0, count);
        Assert.Equal(0, _devices.CallCount(nameof(IDeviceRepository.Save)));
        Assert.Empty(_publisher.Calls);
    }
}
