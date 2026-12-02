using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.Entities;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.ElectricalMonitoring.Application;

public class EquipmentTelemetryServiceTests
{
    private const string DeviceId = "dev-0123456789abcdef0123456789abcdef";
    private const string Serial = "ESP32-0001";
    private readonly Fake<IEquipmentTelemetryRepository> _telemetry = new();
    private readonly Fake<IDeviceLinkAuthority> _authority = new();
    private readonly EquipmentDeviceBinding _binding =
        EquipmentDeviceBinding.Link("equipment-" + Guid.NewGuid().ToString("N"), Ids.Actor, DeviceId, Serial);

    private readonly Fake<ITelemetryBroadcastPort> _broadcast = new();

    private EquipmentTelemetryService CreateSut() => new(null!, _telemetry.Object, _authority.Object, new Fake<IAlertIntakeFacade>().Object,
        broadcast: _broadcast.Object);


    private void LinkedAndVerified()
    {
        _telemetry.Returns(nameof(IEquipmentTelemetryRepository.ByDevice), _binding);
        _telemetry.Returns(nameof(IEquipmentTelemetryRepository.ThresholdsOf), ThresholdConfig.Default());
        _authority.Returns(nameof(IDeviceLinkAuthority.Verify), new AuthorizedDevice(DeviceId, Serial, "store-1"));
    }

    private static DeviceReadingInput Reading(string id, DateTime? at = null) =>
        new(id, at ?? DateTime.UtcNow.AddSeconds(-1), 220, 5, 0.95f, 60, ReadingSources.Replay, null);

    [Fact]
    public async Task Ingest_WhenDeviceIsNotLinked_ThrowsDeviceNotLinkedException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Ingest(DeviceId, Reading("rd-1"), CancellationToken.None);

        // Assert
        await Assert.ThrowsAsync<DeviceNotLinkedException>(act);
    }

    [Fact]
    public async Task Ingest_WhenRegistryNoLongerAuthorizesDevice_ThrowsEquipmentAccessException()
    {
        // Arrange
        _telemetry.Returns(nameof(IEquipmentTelemetryRepository.ByDevice), _binding);
        var sut = CreateSut();

        // Act
        var act = () => sut.Ingest(DeviceId, Reading("rd-1"), CancellationToken.None);

        // Assert
        await Assert.ThrowsAsync<EquipmentAccessException>(act);
    }

    [Fact]
    public async Task Ingest_WhenSerialDiffersFromBinding_ThrowsEquipmentAccessException()
    {
        // Arrange
        _telemetry.Returns(nameof(IEquipmentTelemetryRepository.ByDevice), _binding);
        _authority.Returns(nameof(IDeviceLinkAuthority.Verify), new AuthorizedDevice(DeviceId, "OTHER-SERIAL", "store-1"));
        var sut = CreateSut();

        // Act
        var act = () => sut.Ingest(DeviceId, Reading("rd-1"), CancellationToken.None);

        // Assert
        await Assert.ThrowsAsync<EquipmentAccessException>(act);
    }

    [Fact]
    public async Task Ingest_NewReading_StoresItAndReturnsAccepted()
    {
        // Arrange
        LinkedAndVerified();
        var sut = CreateSut();

        // Act
        var outcome = await sut.Ingest(DeviceId, Reading("rd-1"), CancellationToken.None);

        // Assert
        Assert.Equal(ReadingOutcome.Accepted, outcome);
        var stored = _telemetry.CallsTo(nameof(IEquipmentTelemetryRepository.Add)).Single().Arg<EquipmentMeasurement>();
        Assert.Equal((_binding.Id, "rd-1"), (stored.BindingId, stored.ReadingId));
    }

    [Fact]
    public async Task Ingest_LiveReading_IsAnnouncedToTheStoreOfItsDevice()
    {
        // Arrange
        LinkedAndVerified();
        var sut = CreateSut();

        // Act
        await sut.Ingest(DeviceId, Reading("rd-live"), CancellationToken.None);

        // Assert
        var call = _broadcast.CallsTo(nameof(ITelemetryBroadcastPort.PublishAsync)).Single();
        Assert.Equal("store-1", call.Args[0]);
        var announced = Assert.IsType<LiveTelemetryResource>(call.Args[1]);
        Assert.Equal((_binding.EquipmentId, "rd-live"), (announced.EquipmentId, announced.Reading.ReadingId));
    }

    [Fact]
    public async Task Ingest_ReadingOlderThanTheLiveWindow_IsNotAnnounced()
    {
        // Arrange
        LinkedAndVerified();
        var sut = CreateSut();

        // Act: a buffered reading from two hours ago is history, not live telemetry
        await sut.Ingest(DeviceId, Reading("rd-old", DateTime.UtcNow.AddHours(-2)), CancellationToken.None);

        // Assert
        Assert.Empty(_broadcast.CallsTo(nameof(ITelemetryBroadcastPort.PublishAsync)));
    }

    [Fact]
    public async Task Ingest_IdenticalResend_ReturnsDuplicateWithoutStoring()
    {
        // Arrange
        LinkedAndVerified();
        var at = DateTime.UtcNow.AddSeconds(-1);
        var existing = EquipmentMeasurement.Capture(_binding, "rd-1", at, 220, 5, 0.95f, 60, ReadingSources.Replay, DateTime.UtcNow);
        _telemetry.Returns(nameof(IEquipmentTelemetryRepository.FindReading), existing);
        var sut = CreateSut();

        // Act
        var outcome = await sut.Ingest(DeviceId, Reading("rd-1", at), CancellationToken.None);

        // Assert
        Assert.Equal(ReadingOutcome.Duplicate, outcome);
        Assert.Empty(_telemetry.CallsTo(nameof(IEquipmentTelemetryRepository.Add)));
    }

    [Fact]
    public async Task IngestBatch_ReportsAcceptedDuplicateConflictAndRejectedInRequestOrder()
    {
        // Arrange
        LinkedAndVerified();
        var at = DateTime.UtcNow.AddMinutes(-1);
        var stored = EquipmentMeasurement.Capture(_binding, "rd-dup", at, 220, 5, 0.95f, 60, ReadingSources.Replay, DateTime.UtcNow);
        var conflicting = EquipmentMeasurement.Capture(_binding, "rd-conf", at, 220, 5, 0.95f, 60, ReadingSources.Replay, DateTime.UtcNow);
        _telemetry.Returns(nameof(IEquipmentTelemetryRepository.FindReadings), new List<EquipmentMeasurement> { stored, conflicting });
        var sut = CreateSut();

        // Act
        var outcomes = await sut.IngestBatch(DeviceId, [
            Reading("rd-new", at),
            Reading("rd-dup", at),
            Reading("rd-conf", at) with { Voltage = 230 },
            Reading("rd-bad", at) with { Source = "Unknown" }
        ], CancellationToken.None);

        // Assert
        Assert.Equal([ReadingOutcome.Accepted, ReadingOutcome.Duplicate, ReadingOutcome.Conflict, ReadingOutcome.Rejected],
            outcomes.Select(o => o.Status));
        Assert.Single(_telemetry.CallsTo(nameof(IEquipmentTelemetryRepository.Add)));
        Assert.Single(_telemetry.CallsTo(nameof(IEquipmentTelemetryRepository.MarkStoresSynchronized)));
    }

    [Fact]
    public async Task Thresholds_ReturnsLinkedEquipmentThresholds()
    {
        // Arrange
        LinkedAndVerified();
        var sut = CreateSut();

        // Act
        var result = await sut.Thresholds(DeviceId, CancellationToken.None);

        // Assert
        Assert.Equal(DeviceId, result.DeviceId);
        Assert.Equal(ThresholdConfig.Default().AlertLimitAmps, result.Thresholds.AlertLimitAmps);
    }
}
