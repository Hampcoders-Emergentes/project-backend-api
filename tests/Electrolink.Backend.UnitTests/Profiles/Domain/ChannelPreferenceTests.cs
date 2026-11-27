using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;

namespace Electrolink.Backend.UnitTests.Profiles.Domain;

public class ChannelPreferenceTests
{
    [Fact]
    public void Define_PrimaryAlsoInFallbacks_ThrowsArgumentException()
    {
        // Arrange
        var act = () => ChannelPreference.Define("us-1", "SMS", ["SMS", "EMAIL"], DateTime.UtcNow);

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    [Fact]
    public void Order_PrimaryThenFallbacks_IsNormalizedUpperCase()
    {
        // Arrange / Act
        var preference = ChannelPreference.Define("us-1", "sms", ["email"], DateTime.UtcNow);

        // Assert
        Assert.Equal(["SMS", "EMAIL"], preference.Order);
    }
}
