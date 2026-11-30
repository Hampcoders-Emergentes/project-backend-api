using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.Idempotency;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.REST;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterCertificateResource(
    [Required, StringLength(120)] string TechnicianName,
    [Required, StringLength(60)] string CertificationNumber,
    [StringLength(1000)] string? WorkDescription,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    [StringLength(500)] string? DocumentFileUrl);

/// <summary>Multipart form of a certificate registered with its file (field <c>file</c>).</summary>
public sealed class RegisterCertificateFormResource
{
    [Required, StringLength(120)] public string TechnicianName { get; set; } = "";
    [Required, StringLength(60)] public string CertificationNumber { get; set; } = "";
    [StringLength(1000)] public string? WorkDescription { get; set; }
    [Required] public DateTimeOffset? IssuedAt { get; set; }
    [Required] public DateTimeOffset? ExpiresAt { get; set; }
    public IFormFile? File { get; set; }
}

/// <summary>Maintenance certificates issued by external technicians and their expirations.</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}")]
[Produces("application/json")]
public sealed class MaintenanceCertificatesController(MaintenanceCertificateService certificates) : ControllerBase
{
    /// <summary>Registers the signed record of a maintenance performed by a certified technician (JSON, optional documentFileUrl).</summary>
    [HttpPost("equipment/{equipmentId}/certificates")]
    [Consumes("application/json")]
    [IdempotentEndpoint]
    [ProducesResponseType(typeof(MaintenanceCertificateResource), StatusCodes.Status201Created)]
    public Task<ActionResult<MaintenanceCertificateResource>> Register(string storeId, string equipmentId, RegisterCertificateResource body) =>
        Execute(actor => certificates.Handle(new RegisterCertificateCommand(actor.Id, storeId, equipmentId, body.TechnicianName, body.CertificationNumber,
                body.WorkDescription, body.IssuedAt, body.ExpiresAt, body.DocumentFileUrl), HttpContext.RequestAborted),
            value => Created($"/api/v1/stores/{storeId}/equipment/{equipmentId}/certificates", value));

    /// <summary>
    ///     Registers a certificate with its scanned or digital copy (multipart/form-data, field <c>file</c>): PDF, JPEG, PNG or
    ///     WebP up to 10 MB, checked by content, MIME type and extension. 201 with documentFileUrl pointing to the stored file;
    ///     400 errors.file = REQUIRED | UNSUPPORTED_FORMAT; 413 PAYLOAD_TOO_LARGE. The fields are validated before upload.
    /// </summary>
    [HttpPost("equipment/{equipmentId}/certificates")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(CertificateDocumentPolicy.MaxBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = CertificateDocumentPolicy.MaxBytes + 1024 * 1024)]
    [ProducesResponseType(typeof(MaintenanceCertificateResource), StatusCodes.Status201Created)]
    public async Task<ActionResult<MaintenanceCertificateResource>> RegisterWithFile(string storeId, string equipmentId,
        [FromForm] RegisterCertificateFormResource form)
    {
        var file = form.File;
        if (file is null || file.Length == 0)
            return BadRequest(ErrorBodies.Field("A non-empty certificate file is required in the multipart field 'file'.",
                ErrorCodes.ValidationFailed, "file", ErrorCodes.FieldRequired));
        if (file.Length > CertificateDocumentPolicy.MaxBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge, ErrorBodies.Field("The certificate file must be at most 10 MB.",
                ErrorCodes.PayloadTooLarge, "file", "TOO_LARGE"));
        var header = new byte[CertificateDocumentPolicy.HeaderBytes];
        int read;
        await using (var probe = file.OpenReadStream()) read = await probe.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
        var format = CertificateDocumentPolicy.Accept(header.AsSpan(0, read), file.ContentType, file.FileName);
        if (format == null)
            return BadRequest(ErrorBodies.Field("The certificate must be a PDF, JPEG, PNG or WebP file whose content, MIME type and extension match.",
                ErrorCodes.ValidationFailed, "file", "UNSUPPORTED_FORMAT"));
        await using var content = file.OpenReadStream();
        return await Execute(actor => certificates.Handle(new RegisterCertificateWithDocumentCommand(new RegisterCertificateCommand(actor.Id, storeId,
                equipmentId, form.TechnicianName, form.CertificationNumber, form.WorkDescription, form.IssuedAt!.Value, form.ExpiresAt!.Value, null),
                content, format), HttpContext.RequestAborted),
            value => Created($"/api/v1/stores/{storeId}/equipment/{equipmentId}/certificates", value));
    }

    [HttpGet("equipment/{equipmentId}/certificates")]
    public Task<ActionResult<PagedResult<MaintenanceCertificateResource>>> List(string storeId, string equipmentId, [FromQuery] PageRequest paging) =>
        Execute(async actor => PagedResponse.From(await certificates.Handle(new ListCertificatesQuery(actor.Id, storeId, equipmentId), HttpContext.RequestAborted),
            paging));

    /// <summary>
    ///     Certificates expiring within <paramref name="withinDays"/> days (or already expired) and equipment with no
    ///     certificate. Store managers are also warned automatically at 30 days, 15 days and on expiry.
    /// </summary>
    [HttpGet("compliance/expirations")]
    public Task<ActionResult<CertificateExpirationsResource>> Expirations(string storeId, [FromQuery] int withinDays = 30) =>
        Execute(actor => certificates.Handle(new GetCertificateExpirationsQuery(actor.Id, storeId, withinDays), HttpContext.RequestAborted));

    private async Task<ActionResult<T>> Execute<T>(Func<User, Task<T>> action, Func<T, ActionResult<T>>? created = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { var value = await action(actor); return created != null ? created(value) : Ok(value); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (CertificateConflictException e) { return Conflict(new { message = e.Message }); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
