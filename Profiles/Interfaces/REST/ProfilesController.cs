using Hampcoders.Electrolink.API.Shared.Infrastructure.OpenApi;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Tokens.Claims;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using System.Net.Mime;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Queries;
using Hampcoders.Electrolink.API.Profiles.Domain.Services;
using Hampcoders.Electrolink.API.Profiles.Infrastructure.Interfaces.ASP.Configuration.Extensions.Filters;
using Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Transform;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST;

[Route("api/v1/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
[ServiceFilter(typeof(DomainExceptionFilter))]
[ApiDocTag("Profile endpoints")]
public class ProfilesController(
    IProfileCommandService commandService,
    IProfileQueryService queryService) : BaseProfileController(commandService, queryService)
{
    // GET api/v1/profiles/me
    [HttpGet("me")]
    [ApiDocOperation(Summary = "Get my profile", OperationId = "GetMyProfile")]
    [ProducesResponseType(typeof(MyProfileResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMyProfile()
    {
        var profile = await QueryService.Handle(new GetMyProfileQuery(UserId));
        if (profile is null) return NotFound(new { message = "Profile not found." });
        return Ok(MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile));
    }

    // POST api/v1/profiles/me/complete
    [HttpPost("me/complete")]
    [RefreshesAccessToken]
    [ApiDocOperation(Summary = "Complete my profile with personal data", OperationId = "CompleteProfile")]
    [ProducesResponseType(typeof(MyProfileResource), StatusCodes.Status201Created)]
    public async Task<IActionResult> CompleteProfile([FromBody] CompleteProfileResource resource)
    {
        var command = CompleteProfileCommandFromResourceAssembler.ToCommandFromResource(resource, UserId);
        var profile = await CommandService.Handle(command);
        return StatusCode(StatusCodes.Status201Created, MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile));
    }

    // GET api/v1/profiles/me/status
    [HttpGet("me/status")]
    [ApiDocOperation(Summary = "Get profile status", OperationId = "GetProfileStatus")]
    [ProducesResponseType(typeof(ProfileStatusResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfileStatus()
    {
        var readModel = await QueryService.Handle(new GetProfileStatusQuery(UserId));
        if (readModel is null) return NotFound(new { message = "Profile not found." });
        return Ok(ProfileStatusResourceFromReadModelAssembler.ToResourceFromReadModel(readModel));
    }

    // PATCH api/v1/profiles/me/personal-data
    [HttpPatch("me/personal-data")]
    [ApiDocOperation(Summary = "Update personal data", OperationId = "UpdatePersonalData")]
    [ProducesResponseType(typeof(MyProfileResource), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePersonalData(
        [FromBody] UpdatePersonalDataResource resource)
    {
        var profileId = await GetProfileIdAsync();
        if (profileId is null) return NotFound(new { message = "Profile not found." });

        var command = UpdatePersonalDataCommandFromResourceAssembler
            .ToCommandFromResource(resource, profileId, UserId);
        var profile = await CommandService.Handle(command);
        return Ok(MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile));
    }

    // POST api/v1/profiles/me/picture
    [HttpPost("me/picture")]
    [ApiDocOperation(Summary = "Upload profile picture", OperationId = "UploadProfilePicture")]
    [ProducesResponseType(typeof(MyProfileResource), StatusCodes.Status200OK)]
    public async Task<IActionResult> UploadProfilePicture(IFormFile? file)
    {
        var profileId = await GetProfileIdAsync();
        if (profileId is null) return NotFound(new { message = "Profile not found." });

        // Validated before anything is sent to the storage provider.
        if (file is null || file.Length == 0)
            return BadRequest(ErrorBodies.Field("A non-empty image is required in the multipart field 'file'.", ErrorCodes.ValidationFailed,
                "file", ErrorCodes.FieldRequired));
        if (file.Length > ProfilePhotoPolicy.MaxBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge, ErrorBodies.Field(
                $"The image must be at most {ProfilePhotoPolicy.MaxBytes / (1024 * 1024)} MB.", ErrorCodes.PayloadTooLarge, "file", "TOO_LARGE"));
        var header = new byte[12];
        int read;
        await using (var probe = file.OpenReadStream()) read = await probe.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
        var sniffed = ProfilePhotoPolicy.SniffFormat(header.AsSpan(0, read));
        if (sniffed is null || !ProfilePhotoPolicy.IsAllowedFormat(Path.GetExtension(file.FileName)))
            return BadRequest(ErrorBodies.Field("The image must be a JPEG, PNG or WebP file (.jpg, .jpeg, .png, .webp).",
                ErrorCodes.ValidationFailed, "file", "UNSUPPORTED_FORMAT"));

        using var stream = file.OpenReadStream();
        var fileName = $"{profileId}-{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
        var command = new UploadProfilePictureCommand(profileId, UserId, stream, fileName);
        var profile = await CommandService.Handle(command);

        return Ok(MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile));
    }

    // POST api/v1/profiles/me/deactivate
    [HttpPost("me/deactivate")]
    [RefreshesAccessToken]
    [ApiDocOperation(Summary = "Deactivate profile", OperationId = "DeactivateProfile")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeactivateProfile(
        [FromBody] DeactivateProfileResource resource)
    {
        var profileId = await GetProfileIdAsync();
        if (profileId is null) return NotFound(new { message = "Profile not found." });

        await CommandService.Handle(new DeactivateProfileCommand(
            ProfileId: profileId,
            UserId:    UserId,
            Reason:    resource.Reason,
            Notes:     resource.Notes));
        return NoContent();
    }

    // POST api/v1/profiles/me/reactivate
    [HttpPost("me/reactivate")]
    [RefreshesAccessToken]
    [ApiDocOperation(Summary = "Reactivate profile", OperationId = "ReactivateProfile")]
    [ProducesResponseType(typeof(MyProfileResource), StatusCodes.Status200OK)]
    public async Task<IActionResult> ReactivateProfile()
    {
        var profileId = await GetProfileIdAsync();
        if (profileId is null) return NotFound(new { message = "Profile not found." });

        await CommandService.Handle(new ReactivateProfileCommand(
            ProfileId: profileId,
            UserId:    UserId));

        var profile = await QueryService.Handle(new GetMyProfileQuery(UserId));
        return Ok(MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile!));
    }

    // POST api/v1/profiles/me/photo/upload-url
    [HttpPost("me/photo/upload-url")]
    [ApiDocOperation(Summary = "Get signed upload URL for profile photo", OperationId = "GetProfilePhotoUploadUrl")]
    [ProducesResponseType(typeof(SignedUploadUrlResource), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProfilePhotoUploadUrl()
    {
        var profileId = await GetProfileIdAsync();
        if (profileId is null) return NotFound(new { message = "Profile not found." });

        var signedData = await CommandService.Handle(new GetProfilePhotoUploadUrlCommand(profileId, UserId));
        return Ok(new SignedUploadUrlResource(
            signedData.Url,
            signedData.Signature,
            signedData.Timestamp,
            signedData.ApiKey,
            signedData.Folder,
            signedData.AllowedFormats,
            signedData.MaxBytes));
    }

    // PUT api/v1/profiles/me/photo
    [HttpPut("me/photo")]
    [ApiDocOperation(Summary = "Update profile photo after direct upload", OperationId = "UpdateProfilePhoto")]
    [ProducesResponseType(typeof(MyProfileResource), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateProfilePhoto(
        [FromBody] UpdateProfilePhotoResource resource)
    {
        var profileId = await GetProfileIdAsync();
        if (profileId is null) return NotFound(new { message = "Profile not found." });
        if (!ProfilePhotoPolicy.IsAllowedFormat(resource.Format))
            return BadRequest(ErrorBodies.Field("format must be jpg, jpeg, png or webp.", ErrorCodes.ValidationFailed, "format", "UNSUPPORTED_FORMAT"));
        if (resource.SizeBytes <= 0 || resource.SizeBytes > ProfilePhotoPolicy.MaxBytes)
            return BadRequest(ErrorBodies.Field($"sizeBytes must be between 1 and {ProfilePhotoPolicy.MaxBytes}.", ErrorCodes.ValidationFailed,
                "sizeBytes", ErrorCodes.FieldOutOfRange));

        var command = UpdateProfilePhotoCommandFromResourceAssembler
            .ToCommandFromResource(profileId, UserId, resource);
        var profile = await CommandService.Handle(command);
        return Ok(MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile));
    }

    // DELETE api/v1/profiles/me/photo
    [HttpDelete("me/photo")]
    [ApiDocOperation(Summary = "Remove profile photo", OperationId = "RemoveProfilePhoto")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveProfilePhoto()
    {
        var profileId = await GetProfileIdAsync();
        if (profileId is null) return NotFound(new { message = "Profile not found." });

        await CommandService.Handle(new RemoveProfilePhotoCommand(profileId, UserId));
        return NoContent();
    }
}
