namespace Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;

public sealed record ComplianceSignatureSnapshot(string SignatureId, string SignerName, string SignerTitle, DateTime SignedAtUtc, byte[] ImagePng);

/// <summary>Public ACL of Profiles &amp; Preferences: the signature in use for a store's official documents (internal callers).</summary>
public interface IComplianceSignatureFacade
{
    Task<ComplianceSignatureSnapshot?> LatestSignature(string storeId, CancellationToken ct);
}
