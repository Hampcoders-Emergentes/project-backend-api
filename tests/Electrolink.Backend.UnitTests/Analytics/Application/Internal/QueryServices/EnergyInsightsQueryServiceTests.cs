using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Repositories;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Services;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.QueryServices;
using static Electrolink.Backend.UnitTests.Analytics.Application.Internal.AnalyticsTestData;

namespace Electrolink.Backend.UnitTests.Analytics.Application.Internal.QueryServices;

public class EnergyInsightsQueryServiceTests
{
    private static readonly DateTime Period2Start = Start.AddDays(1);
    private readonly Fake<IStoreMeasurementPort> _measurements = Measurements();

    private EnergyInsightsQueryService CreateSut() => new(_measurements.Object, Rates().Object);

    private static CompareConsumptionPeriodsQuery CompareQuery() =>
        new(Ids.Actor, Ids.Store, Start, Start.AddHours(1), Period2Start, Period2Start.AddHours(1));


    [Fact]
    public async Task Handle_CompareWhenSecondPeriodDoublesLoad_ReportsHundredPercentIncrease()
    {
        // Arrange
        var samples = ConstantLoad("eq-1", Start, 1, 1).Concat(ConstantLoad("eq-1", Period2Start, 1, 2));
        _measurements.Returns(nameof(IStoreMeasurementPort.Load), Set(new Dictionary<string, string> { ["eq-1"] = "Fridge" }, samples));
        var sut = CreateSut();

        // Act
        var result = await sut.Handle(CompareQuery(), CancellationToken.None);

        // Assert
        Assert.Equal(100d, result.KwhChangePercent);
    }

    [Fact]
    public async Task Handle_CompareWithEnoughSamplesInBothPeriods_ReportsSufficientData()
    {
        // Arrange
        var samples = ConstantLoad("eq-1", Start, 1, 1).Concat(ConstantLoad("eq-1", Period2Start, 1, 2));
        _measurements.Returns(nameof(IStoreMeasurementPort.Load), Set(new Dictionary<string, string> { ["eq-1"] = "Fridge" }, samples));
        var sut = CreateSut();

        // Act
        var result = await sut.Handle(CompareQuery(), CancellationToken.None);

        // Assert
        Assert.Equal(DataQuality.Sufficient, result.DataQuality);
    }

    [Fact]
    public async Task Handle_CompareWithoutSamples_ReportsInsufficientDataAndNullChange()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.Handle(CompareQuery(), CancellationToken.None);

        // Assert
        Assert.Equal((DataQuality.InsufficientData, (double?)null), (result.DataQuality, result.KwhChangePercent));
    }
}
