using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;

namespace Electrolink.Backend.UnitTests.Analytics.Domain;

public class ChecklistInspectorTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Register_WithValidData_TrimsTextAndBuildsCaseInsensitiveKey()
    {
        // Act
        var inspector = ChecklistInspector.Register("store-1", "  emp-01 ", "  Ana Quispe ", "  Gerente ", true, Now);

        // Assert
        Assert.StartsWith("inspector-", inspector.Id);
        Assert.Equal(("emp-01", "EMP-01", "Ana Quispe", "Gerente", true), (inspector.StaffCode, inspector.StaffCodeKey, inspector.FullName, inspector.JobTitle, inspector.IsDefault));
    }

    [Fact]
    public void Register_WithBlankJobTitle_StoresNull()
    {
        // Act
        var inspector = ChecklistInspector.Register("store-1", "EMP-01", "Ana Quispe", "   ", false, Now);

        // Assert
        Assert.Null(inspector.JobTitle);
    }

    [Theory]
    [InlineData("", "Ana Quispe")]
    [InlineData("   ", "Ana Quispe")]
    [InlineData("EMP-01", "A")]
    [InlineData("EMP-01", "")]
    public void Register_WithMissingOrShortText_Throws(string code, string name) =>
        Assert.Throws<ArgumentException>(() => ChecklistInspector.Register("store-1", code, name, null, false, Now));

    [Fact]
    public void Register_WithTooLongValues_Throws()
    {
        Assert.Throws<ArgumentException>(() => ChecklistInspector.Register("store-1", new string('x', 61), "Ana Quispe", null, false, Now));
        Assert.Throws<ArgumentException>(() => ChecklistInspector.Register("store-1", "EMP-01", new string('x', 121), null, false, Now));
        Assert.Throws<ArgumentException>(() => ChecklistInspector.Register("store-1", "EMP-01", "Ana Quispe", new string('x', 121), false, Now));
    }

    [Fact]
    public void ClearDefault_OnDefaultInspector_RemovesFlagAndTouchesUpdateTime()
    {
        // Arrange
        var inspector = ChecklistInspector.Register("store-1", "EMP-01", "Ana Quispe", null, true, Now);
        var later = Now.AddMinutes(5);

        // Act
        inspector.ClearDefault(later);

        // Assert
        Assert.Equal((false, later), (inspector.IsDefault, inspector.UpdatedAtUtc));
    }

    [Fact]
    public void ClearDefault_OnNonDefaultInspector_ChangesNothing()
    {
        // Arrange
        var inspector = ChecklistInspector.Register("store-1", "EMP-01", "Ana Quispe", null, false, Now);

        // Act
        inspector.ClearDefault(Now.AddMinutes(5));

        // Assert
        Assert.Equal(Now, inspector.UpdatedAtUtc);
    }
}
