using Hampcoders.Electrolink.API.IoTDevices.Interfaces.ACL;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Queries;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Domain.Services;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces.ASP.ErrorHandling;

namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Components;

public class RequestAuthorizationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        IUserQueryService userQueryService,
        ITokenService tokenService)
    {
        // GetEndpoint() puede ser null si el middleware corre antes del routing (ej. Swagger)
        var endpoint = context.GetEndpoint();
        var allowAnonymous = endpoint?.Metadata?.Any(m => m.GetType() == typeof(AllowAnonymousAttribute)) ?? false;

        if (allowAnonymous)
        {
            await next(context);
            return;
        }

        // Machine endpoints accept only their own credential; a human token never unlocks them, and they never fall back to one.
        if (endpoint?.Metadata.GetMetadata<RequireDeviceKeyAttribute>() is not null)
        {
            var presented = context.Request.Headers[RequireDeviceKeyAttribute.HeaderName].FirstOrDefault();
            var device = string.IsNullOrEmpty(presented)
                ? null
                : await context.RequestServices.GetRequiredService<IDeviceCredentialAuthenticator>()
                    .AuthenticateAsync(presented, context.RequestAborted);
            if (device is null)
            {
                await ApiProblemDetails.WriteAsync(context, StatusCodes.Status401Unauthorized, "A valid device key is required.");
                return;
            }
            context.Features.Set(new MachineAuthenticationFeature(MachineAuthenticationFeature.Device, device.DeviceId));
            context.Items[AuthenticatedDevice.ItemKey] = device;
            await next(context);
            return;
        }

        if (endpoint?.Metadata.GetMetadata<RequireInternalApiKeyAttribute>() is not null)
        {
            var presented = context.Request.Headers[RequireInternalApiKeyAttribute.HeaderName].FirstOrDefault();
            var configured = context.RequestServices.GetRequiredService<IConfiguration>()[RequireInternalApiKeyAttribute.ConfigurationKey];
            if (!ApiKeyComparer.Matches(presented, configured))
            {
                await ApiProblemDetails.WriteAsync(context, StatusCodes.Status401Unauthorized, "A valid internal API key is required.");
                return;
            }
            context.Features.Set(new MachineAuthenticationFeature(MachineAuthenticationFeature.Internal, "internal"));
            await next(context);
            return;
        }

        var token = context.Request.Headers["Authorization"].FirstOrDefault()?.Split(" ").Last();
        // Browsers cannot attach headers to WebSocket/SSE upgrades; SignalR sends the JWT as ?access_token=.
        if (string.IsNullOrEmpty(token) && context.Request.Path.StartsWithSegments("/hubs"))
            token = context.Request.Query["access_token"].FirstOrDefault();

        if (string.IsNullOrEmpty(token))
        {
            await ApiProblemDetails.WriteAsync(context, StatusCodes.Status401Unauthorized, "A valid access token is required.");
            return;
        }

        var userId = await tokenService.ValidateToken(token);

        if (string.IsNullOrEmpty(userId))
        {
            await ApiProblemDetails.WriteAsync(context, StatusCodes.Status401Unauthorized, "The access token is invalid or has expired.");
            return;
        }

        var user = await userQueryService.Handle(new GetUserByIdQuery(userId));

        if (user == null)
        {
            await ApiProblemDetails.WriteAsync(context, StatusCodes.Status401Unauthorized, "The account of this access token no longer exists.");
            return;
        }

        // M3.27: a valid token does not keep a Suspended/PendingVerification account usable.
        if (user.Status != EUserStatus.Active)
        {
            await ApiProblemDetails.WriteAsync(context, StatusCodes.Status403Forbidden, "The account is not active.",
                errorCode: Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions.ErrorCodes.AccountNotActive);
            return;
        }

        // Channel separation: worker (PIN) tokens only reach the mobile worker endpoints, and those reject manager tokens.
        var workerAccess = endpoint?.Metadata.GetMetadata<WorkerAccessAttribute>();
        if (user.Role == AccessRole.Worker && workerAccess is null)
        {
            await ApiProblemDetails.WriteAsync(context, StatusCodes.Status403Forbidden, "Worker accounts can only use the mobile worker endpoints.");
            return;
        }
        if (user.Role != AccessRole.Worker && workerAccess is { WorkersOnly: true })
        {
            await ApiProblemDetails.WriteAsync(context, StatusCodes.Status403Forbidden, "This endpoint is reserved to worker accounts.");
            return;
        }

        context.Items["User"] = user;
        context.Items["AccessRole"] = user.Role.ToString();

        await next(context);
    }


}
