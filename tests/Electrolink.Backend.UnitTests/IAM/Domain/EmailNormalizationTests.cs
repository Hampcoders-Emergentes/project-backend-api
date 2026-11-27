using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.IAM.Domain;

public sealed class EmailNormalizationTests
{
    [Theory]
    [InlineData("Manager@Example.COM", "manager@example.com")]
    [InlineData("  manager@example.com  ", "manager@example.com")]
    [InlineData("\tMANAGER@EXAMPLE.COM\n", "manager@example.com")]
    public void From_and_Normalize_produce_the_same_canonical_address(string raw, string expected)
    {
        Assert.Equal(expected, Email.Normalize(raw));
        Assert.Equal(expected, Email.From(raw).Value);
    }

    [Fact]
    public void Normalize_tolerates_null() => Assert.Equal("", Email.Normalize(null));
}
