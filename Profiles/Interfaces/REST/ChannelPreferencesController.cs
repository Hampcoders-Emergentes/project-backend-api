using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST;

public sealed record UpdateChannelPreferencesResource(string PrimaryChannel, IReadOnlyList<string>? FallbackChannels);

/// <param name="IsConfigured">US36 S3: false while the default order is used; AvailableChannels lists the options.</param>
public sealed record ChannelPreferencesResource(bool IsConfigured, string PrimaryChannel, IReadOnlyList<string> FallbackChannels,
    IReadOnlyList<string> AvailableChannels, DateTime? UpdatedAtUtc);

/// <summary>Preferred alert channels of the signed-in manager (US36). Critical alerts follow primary, then fallbacks in order.</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/profiles/me/notification-channels")]
[Produces("application/json")]
public sealed class ChannelPreferencesController(IChannelPreferenceRepository preferences) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        if (HttpContext.Items["User"] is not User user) return Unauthorized();
        return Ok(Resource(await preferences.Find(user.Id.Value, HttpContext.RequestAborted)));
    }

    [HttpPut]
    public async Task<IActionResult> Put(UpdateChannelPreferencesResource body)
    {
        if (HttpContext.Items["User"] is not User user) return Unauthorized();
        try
        {
            var now = DateTime.UtcNow;
            var current = await preferences.Find(user.Id.Value, HttpContext.RequestAborted);
            if (current == null) preferences.Add(current = ChannelPreference.Define(user.Id.Value, body.PrimaryChannel, body.FallbackChannels, now));
            else current.Change(body.PrimaryChannel, body.FallbackChannels, now);
            await preferences.Save(HttpContext.RequestAborted);
            return Ok(Resource(current));
        }
        catch (ArgumentException e) { return BadRequest(ErrorBodies.Coded(e.Message, ErrorCodes.ValidationFailed)); }
    }

    private static ChannelPreferencesResource Resource(ChannelPreference? p) => p == null
        ? new(false, AlertChannels.DefaultOrder[0], AlertChannels.DefaultOrder.Skip(1).ToList(), AlertChannels.All, null)
        : new(true, p.PrimaryChannel, p.FallbackChannels, AlertChannels.All, p.UpdatedAtUtc);
}
