using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;

namespace Electrolink.Backend.UnitTests.Subscriptions.Domain;

public class PlanCatalogTests
{
    [Fact]
    public void EnsureRoom_BasicSecondStore_ThrowsPlanLimitExceeded()
    {
        // Arrange
        var act = () => PlanLimitGuard.EnsureRoom(PlanCatalog.Basic, PlanCatalog.Basic.MaxStores, 1, "stores");

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.IsType<PlanLimitExceededException>(exception);
    }

    [Fact]
    public void EnsureRoom_EnterpriseUnlimited_Accepts()
    {
        // Arrange
        var act = () => PlanLimitGuard.EnsureRoom(PlanCatalog.Enterprise, PlanCatalog.Enterprise.MaxStores, 10_000, "stores");

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public void From_Enterprise_ParsesPlan()
    {
        // Arrange / Act
        var plan = PlanType.From("enterprise");

        // Assert
        Assert.True(plan.IsEnterprise);
    }
}
