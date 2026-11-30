using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;

namespace Electrolink.Backend.UnitTests.IAM.Domain;

/// <summary>US37 S3: email + password sign-in locks after 5 consecutive failures for 15 minutes.</summary>
public sealed class ManagerSignInLockoutTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Fifth_consecutive_failure_locks_for_fifteen_minutes()
    {
        var user = IamTestData.NewUser();
        for (var i = 0; i < 4; i++) Assert.False(user.CompletePasswordSignIn(false, Now));

        var locked = Assert.Throws<AccountLockedException>(() => user.CompletePasswordSignIn(false, Now));

        Assert.Equal(Now.AddMinutes(15), locked.LockedUntilUtc);
        Assert.True(user.IsSignInLocked(Now.AddMinutes(14)));
        Assert.Throws<AccountLockedException>(() => user.CompletePasswordSignIn(true, Now.AddMinutes(1)));
        Assert.True(user.CompletePasswordSignIn(true, Now.AddMinutes(15).AddSeconds(1)));
    }

    [Fact]
    public void Success_resets_the_counter()
    {
        var user = IamTestData.NewUser();
        for (var i = 0; i < 4; i++) user.CompletePasswordSignIn(false, Now);
        Assert.True(user.CompletePasswordSignIn(true, Now));
        Assert.Equal(0, user.FailedSignInAttempts);
        for (var i = 0; i < 4; i++) Assert.False(user.CompletePasswordSignIn(false, Now));
    }

    [Fact]
    public void Reactivation_clears_the_lockout()
    {
        var user = IamTestData.NewUser();
        for (var i = 0; i < 4; i++) user.CompletePasswordSignIn(false, Now);
        Assert.Throws<AccountLockedException>(() => user.CompletePasswordSignIn(false, Now));
        user.Activate();
        Assert.False(user.IsSignInLocked(DateTime.UtcNow));
    }
}
