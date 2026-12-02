using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Electrolink.Backend.UnitTests.ElectricalMonitoring.Application;

public class MeasurementSeriesTests
{
    private const string From = "2026-01-01T00:00:00Z";

    [Fact]
    public void Parse_DerivesBucketWidthFromRangeAndBucketCount()
    {
        // Act: 365 days into 120 buckets
        var query = MeasurementSeriesQuery.Parse(From, "2027-01-01T00:00:00Z", null);

        // Assert
        Assert.Equal((int)Math.Ceiling(365 * 86_400d / 120), query.BucketSeconds);
    }

    [Theory]
    [InlineData("2026-01-01T00:00:00Z", "2027-01-03T00:00:00Z", 120)] // more than 366 days
    [InlineData("2026-01-02T00:00:00Z", "2026-01-01T00:00:00Z", 120)] // from after to
    [InlineData("2026-01-01T00:00:00Z", "2026-01-02T00:00:00Z", 0)]
    [InlineData("2026-01-01T00:00:00Z", "2026-01-02T00:00:00Z", 501)]
    [InlineData("2026-01-01T00:00:00", "2026-01-02T00:00:00", 120)] // no offset
    public void Parse_WithInvalidInput_ThrowsArgumentException(string from, string to, int buckets)
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => MeasurementSeriesQuery.Parse(from, to, buckets));
    }

    [Fact]
    public async Task GetSeries_PlacesBucketsByIndexAndTotalsTheReadings()
    {
        // Arrange
        var access = new Fake<IStoreAccessFacade>().Returns(nameof(IStoreAccessFacade.RequireEquipment),
            new EquipmentSnapshot("equipment-1", "Plancha", "area-1", "Cocina"));
        var telemetry = new Fake<IEquipmentTelemetryRepository>().Returns(nameof(IEquipmentTelemetryRepository.Series), new List<SeriesBucketRow>
        {
            new(0, 10, DateTime.UtcNow, 0, null, 220, 218, 222, 5, 1, 9, 0.95f, 0.9f, 1, 60, 59.9f, 60.1f, null, null, null),
            new(3, 5, DateTime.UtcNow, 2, "OVERCURRENT", 221, 219, 223, 12, 8, 14, 0.9f, 0.85f, 0.95f, 60, 59.8f, 60.2f, 70, 60, 80),
        });
        var sut = new EquipmentTelemetryService(access.Object, telemetry.Object, new Fake<IDeviceLinkAuthority>().Object,
            new Fake<IAlertIntakeFacade>().Object);
        var query = MeasurementSeriesQuery.Parse(From, "2026-01-01T01:00:00Z", 60); // 60 s buckets

        // Act
        var series = await sut.GetSeries(Ids.Actor, "store-1", "area-1", "equipment-1", query, CancellationToken.None);

        // Assert
        Assert.Equal(15, series.TotalReadings);
        Assert.Equal(60, series.BucketSeconds);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 3, 0, DateTimeKind.Utc), series.Buckets[1].StartUtc);
        Assert.Equal(2, series.Buckets[1].AnomalyCount);
        Assert.Null(series.Buckets[0].TemperatureCelsius);
        Assert.Equal(new SeriesStat(70, 60, 80), series.Buckets[1].TemperatureCelsius);
    }
}
