using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;

namespace Electrolink.Backend.UnitTests.EnergyMaintenance;

internal static class EnergyMaintenanceTestData
{
    public static EnergyMeasurementSet EnergySet(IReadOnlyDictionary<string, string> names, IEnumerable<PowerSample> samples) =>
        new(names, samples.ToList());

    public static Fake<IEnergyMeasurementPort> EnergyMeasurements(bool canAccess = true)
    {
        var fake = new Fake<IEnergyMeasurementPort>().Returns(nameof(IEnergyMeasurementPort.CanAccess), canAccess);
        return fake.Returns(nameof(IEnergyMeasurementPort.Load), EnergySet(new Dictionary<string, string>(), []));
    }
}
