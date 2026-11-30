using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.Shared.Domain;

public class AnomalyTypesTests
{
    [Theory]
    [InlineData("CurrentLeakage", "CURRENT_LEAKAGE")]
    [InlineData("VoltageSpike", "VOLTAGE_SWELL")]
    [InlineData("OVERVOLTAGE", "VOLTAGE_SWELL")]
    [InlineData("MoistureHazard", "MOISTURE_HAZARD")]
    [InlineData("HighTemperature", "HIGH_TEMPERATURE")]
    [InlineData("UnusualConsumptionPattern", "UNUSUAL_CONSUMPTION")]
    [InlineData("ConnectionLost", "CONNECTION_LOST")]
    [InlineData("OVERCURRENT", "OVERCURRENT")]
    public void Normalize_WithDetectorOrLegacyName_ReturnsCanonicalCode(string detected, string expected)
    {
        // Act
        var code = AnomalyTypes.Normalize(detected);

        // Assert
        Assert.Equal(expected, code);
    }

    [Fact]
    public void Normalize_WithEveryCanonicalCode_IsIdempotent()
    {
        // Act
        var codes = AnomalyTypes.All.Select(AnomalyTypes.Normalize).ToList();

        // Assert
        Assert.Equal(AnomalyTypes.All, codes);
        Assert.All(codes, c => Assert.Matches("^[A-Z]+(_[A-Z]+)*$", c));
    }

    [Fact]
    public void Normalize_WithUnknownName_ThrowsArgumentException()
    {
        // Act
        var act = () => AnomalyTypes.Normalize("Gremlins");

        // Assert
        Assert.Throws<ArgumentException>(act);
    }
}
