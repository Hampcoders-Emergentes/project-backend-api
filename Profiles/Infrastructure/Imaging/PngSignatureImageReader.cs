using Hampcoders.Electrolink.API.Profiles.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Reporting;

namespace Hampcoders.Electrolink.API.Profiles.Infrastructure.Imaging;

public sealed class PngSignatureImageReader : ISignatureImageReader
{
    public (int Width, int Height) Inspect(byte[] png)
    {
        var image = RasterImage.FromPng(png, maxPixels: 2_000_000);
        return (image.Width, image.Height);
    }
}
