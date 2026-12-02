using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Realtime;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Microsoft.Extensions.Logging.Abstractions;

namespace Electrolink.Backend.UnitTests.ElectricalMonitoring.Infrastructure;

public class RealtimeTelemetryAdapterTests
{
    private readonly Fake<IStoreRealtimeChannel> _channel = new();

    private RealtimeTelemetryAdapter CreateSut() => new(_channel.Object, NullLogger<RealtimeTelemetryAdapter>.Instance);

    private static LiveTelemetryResource Telemetry(string equipmentId, string? anomaly = null) => new(equipmentId,
        new("rd-1", DateTime.UtcNow, DateTime.UtcNow, "EXPLICIT_OFFSET", 220, 5, 0.95f, 60, "EdgeDevice", 1.1f, anomaly,
            anomaly == null ? null : "Critical", null, null, null));

    [Fact]
    public async Task PublishAsync_SendsTheReceiveTelemetryEventToTheStoreGroup()
    {
        // Act
        await CreateSut().PublishAsync("store-1", Telemetry("equipment-throttle-a"), CancellationToken.None);

        // Assert
        var call = _channel.CallsTo(nameof(IStoreRealtimeChannel.PublishAsync)).Single();
        Assert.Equal(("store-1", "ReceiveTelemetry"), (call.Args[0], call.Args[1]));
    }

    [Fact]
    public async Task PublishAsync_ForTheSameEquipmentWithinTheInterval_SendsOnlyTheFirst()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await sut.PublishAsync("store-1", Telemetry("equipment-throttle-b"), CancellationToken.None);
        await sut.PublishAsync("store-1", Telemetry("equipment-throttle-b"), CancellationToken.None);

        // Assert
        Assert.Single(_channel.CallsTo(nameof(IStoreRealtimeChannel.PublishAsync)));
    }

    [Fact]
    public async Task PublishAsync_WithAnAnomaly_BypassesTheThrottle()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await sut.PublishAsync("store-1", Telemetry("equipment-throttle-c"), CancellationToken.None);
        await sut.PublishAsync("store-1", Telemetry("equipment-throttle-c", "OVERCURRENT"), CancellationToken.None);

        // Assert
        Assert.Equal(2, _channel.CallsTo(nameof(IStoreRealtimeChannel.PublishAsync)).Count);
    }

    [Fact]
    public async Task PublishAsync_WhenThePushChannelFails_DoesNotThrow()
    {
        // Arrange
        _channel.Throws(nameof(IStoreRealtimeChannel.PublishAsync), new InvalidOperationException("hub down"));

        // Act & Assert
        await CreateSut().PublishAsync("store-1", Telemetry("equipment-throttle-d"), CancellationToken.None);
    }
}
