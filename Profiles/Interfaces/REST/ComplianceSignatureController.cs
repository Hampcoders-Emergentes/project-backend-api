using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST;

/// <param name="ImageBase64">PNG image, raw base64 or a data:image/png;base64 URL (at most 256 KB).</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterSignatureResource(
    [Required, StringLength(120)] string SignerName,
    [Required, StringLength(120)] string SignerTitle,
    [Required, StringLength(360_000)] string ImageBase64);

/// <summary>The store manager's digital compliance signature (US40) used in official OHS documents.</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/compliance/signature")]
[Produces("application/json")]
public sealed class ComplianceSignatureController(ComplianceSignatureService signatures) : ControllerBase
{
    /// <summary>Stores the store manager's handwritten signature (PNG) used in official documents.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ComplianceSignatureResource), StatusCodes.Status201Created)]
    public async Task<ActionResult<ComplianceSignatureResource>> Register(string storeId, RegisterSignatureResource body)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        return await Execute(async () => Created($"/api/v1/stores/{storeId}/compliance/signature",
            await signatures.Handle(new RegisterSignatureCommand(actor.Id, storeId, body.SignerName, body.SignerTitle, body.ImageBase64),
                HttpContext.RequestAborted)));
    }

    /// <summary>Metadata of the signature in use.</summary>
    [HttpGet]
    public async Task<ActionResult<ComplianceSignatureResource>> Get(string storeId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        return await Execute(async () => Ok(await signatures.Handle(new GetSignatureQuery(actor.Id, storeId), HttpContext.RequestAborted)));
    }

    [HttpGet("image")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "image/png")]
    public async Task<IActionResult> GetImage(string storeId)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            var (png, hash) = await signatures.SignatureImage(new GetSignatureQuery(actor.Id, storeId), HttpContext.RequestAborted);
            Response.Headers.CacheControl = "private, no-store";
            Response.Headers.ETag = $"\"{hash}\"";
            return File(png, "image/png");
        }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
    }

    private static async Task<ActionResult<ComplianceSignatureResource>> Execute(Func<Task<ActionResult<ComplianceSignatureResource>>> action)
    {
        try { return await action(); }
        catch (HierarchyNotFoundException notFound) { return new NotFoundObjectResult(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (ArgumentException e) { return new BadRequestObjectResult(new { message = e.Message }); }
    }
}
