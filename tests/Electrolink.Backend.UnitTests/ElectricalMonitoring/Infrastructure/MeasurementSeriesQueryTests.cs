using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Electrolink.Backend.UnitTests.ElectricalMonitoring.Infrastructure;

public class MeasurementSeriesQueryTests
{
    [Fact]
    public void SeriesQuery_IsOneGroupedAggregateOverTheBindingIndex()
    {
        // Arrange: no connection is opened, the provider only translates the LINQ to SQL
        var options = new DbContextOptionsBuilder<ElectroLinkDbContext>().UseNpgsql("Host=localhost;Database=none").Options;
        using var context = new ElectroLinkDbContext(options);
        var repository = new EquipmentTelemetryRepository(context);
        var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // Act
        var sql = repository.SeriesQuery(Ids.Actor, "equipment-1", from, from.AddDays(365), 262_800).ToQueryString();

        // Assert
        Assert.Contains("GROUP BY", sql, StringComparison.Ordinal);
        Assert.Contains("floor(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AVG(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("OFFSET", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("\"stores\"", sql, StringComparison.Ordinal);
    }
}
