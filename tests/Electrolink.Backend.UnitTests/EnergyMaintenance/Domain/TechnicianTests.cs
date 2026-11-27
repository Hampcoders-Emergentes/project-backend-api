using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.ACL;

namespace Electrolink.Backend.UnitTests.EnergyMaintenance.Domain;

public class TechnicianTests
{
    private static Technician Tech(string name, string specialty, bool available, string? cert = null) =>
        Technician.Register(Ids.Store, name, specialty, "+51999111222", null, null, cert, null, available, DateTime.UtcNow);

    [Fact]
    public void Register_WithoutPhoneOrEmail_ThrowsArgumentException()
    {
        // Arrange
        var act = () => Technician.Register(Ids.Store, "Ana", "ELECTRICAL", null, null, null, null, null, true, DateTime.UtcNow);

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    [Fact]
    public void Register_UnknownSpecialty_ThrowsArgumentException()
    {
        // Arrange
        var act = () => Tech("Ana", "PLUMBING", true);

        // Act
        var exception = Record.Exception(act);

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    [Fact]
    public async Task AvailableAlternatives_PrefersSameSpecialtyAndSkipsUnavailable()
    {
        // Arrange
        var busy = Tech("Busy", "ELECTRICAL", false);
        var hvac = Tech("Aaron", "HVAC", true);
        var electrician = Tech("Zoe", "ELECTRICAL", true);
        var repository = new Fake<ITechnicianRepository>().Returns(nameof(ITechnicianRepository.ListByStore), new List<Technician> { busy, hvac, electrician });
        var sut = new TechnicianDirectoryFacade(repository.Object);

        // Act
        var result = await sut.AvailableAlternatives(Ids.Store, "ELECTRICAL", busy.Id, 5, CancellationToken.None);

        // Assert
        Assert.Equal(["Zoe", "Aaron"], result.Select(t => t.FullName));
    }
}
