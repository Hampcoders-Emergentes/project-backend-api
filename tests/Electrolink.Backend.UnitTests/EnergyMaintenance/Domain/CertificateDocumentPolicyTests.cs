using System.Text;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;

namespace Electrolink.Backend.UnitTests.EnergyMaintenance.Domain;

public class CertificateDocumentPolicyTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 rest");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0];

    [Theory]
    [InlineData("pdf", "application/pdf", "cert.pdf")]
    [InlineData("png", "image/png", "cert.PNG")]
    [InlineData("jpg", "image/jpeg; charset=binary", "cert.jpeg")]
    public void Accept_WhenContentMimeAndExtensionAgree_ReturnsFormat(string format, string contentType, string fileName)
    {
        // Arrange
        var header = format switch { "pdf" => Pdf, "png" => Png, _ => Jpeg };

        // Act
        var accepted = CertificateDocumentPolicy.Accept(header, contentType, fileName);

        // Assert
        Assert.Equal(format, accepted);
    }

    [Theory]
    [InlineData("image/png", "cert.pdf")]
    [InlineData("application/pdf", "cert.png")]
    [InlineData("application/octet-stream", "cert.pdf")]
    public void Accept_WhenMimeOrExtensionDisagreesWithContent_ReturnsNull(string contentType, string fileName)
    {
        // Act
        var accepted = CertificateDocumentPolicy.Accept(Pdf, contentType, fileName);

        // Assert
        Assert.Null(accepted);
    }

    [Fact]
    public void Accept_WithTextRenamedAsPdf_ReturnsNull()
    {
        // Act
        var accepted = CertificateDocumentPolicy.Accept(Encoding.ASCII.GetBytes("hello world!"), "application/pdf", "cert.pdf");

        // Assert
        Assert.Null(accepted);
    }
}
