namespace Hampcoders.Electrolink.API.Profiles.Application.Internal.OutboundServices;

/// <summary>Outbound port: decodes a signature image to prove it is usable in documents.</summary>
public interface ISignatureImageReader
{
    /// <exception cref="ArgumentException">Not a supported PNG image.</exception>
    (int Width, int Height) Inspect(byte[] png);
}
