namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Resources;

/// <summary>
///     Direct signed upload to the storage provider (Cloudinary). POST the file to <see cref="Url"/> as multipart form data with
///     the fields file, api_key (= <see cref="ApiKey"/>), timestamp, signature, folder and allowed_formats, using exactly the
///     values returned here. <see cref="MaxBytes"/> is enforced by the client and again when the photo is registered.
/// </summary>
public record SignedUploadUrlResource(
    string Url,
    string Signature,
    long Timestamp,
    string ApiKey,
    string Folder,
    string? AllowedFormats,
    long? MaxBytes
);
