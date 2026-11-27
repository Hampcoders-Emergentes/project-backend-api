using Hampcoders.Electrolink.API.Notifications.Domain.Model;

namespace Electrolink.Backend.UnitTests.Notifications.Domain;

public class AlertDispatchFallbackTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Queue_FallbackTier_StartsOnStandby()
    {
        // Arrange / Act
        var dispatch = AlertDispatch.Queue("alert-1", "store-1", "EMAIL", "a@b.pe", Now, tier: 1, isCritical: true);

        // Assert
        Assert.Equal(AlertDispatch.Standby, dispatch.Status);
    }

    [Fact]
    public void ShouldFallBack_CriticalAfterFirstFailure_IsTrue()
    {
        // Arrange
        var dispatch = AlertDispatch.Queue("alert-1", "store-1", "SMS", "+51999", Now, tier: 0, isCritical: true);

        // Act
        dispatch.MarkAttemptFailed("gateway down", Now);

        // Assert
        Assert.True(dispatch.ShouldFallBack);
    }

    [Fact]
    public void ShouldFallBack_NonCriticalBeforeRetriesExhausted_IsFalse()
    {
        // Arrange
        var dispatch = AlertDispatch.Queue("alert-1", "store-1", "SMS", "+51999", Now, tier: 0, isCritical: false);

        // Act
        dispatch.MarkAttemptFailed("gateway down", Now);

        // Assert
        Assert.False(dispatch.ShouldFallBack);
    }

    [Fact]
    public void Activate_Standby_BecomesPendingWithReason()
    {
        // Arrange
        var dispatch = AlertDispatch.Queue("alert-1", "store-1", "EMAIL", "a@b.pe", Now, tier: 1, isCritical: true);

        // Act
        dispatch.Activate("SMS failed", Now);

        // Assert
        Assert.Equal((AlertDispatch.Pending, "SMS failed"), (dispatch.Status, dispatch.RerouteReason));
    }
}
