using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.IAM.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;

namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST;

/// <summary>Audit trail of a store, for its owner. Includes denied attempts made against the store by other accounts.</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/audit-logs")]
[Produces("application/json")]
public sealed class StoreAuditLogsController(AuditLogQueryService service) : ControllerBase
{
    /// <summary>
    ///     Operational and security events of the store, newest first. Filters: from/to (ISO timestamps with offset, max 31 days),
    ///     category=SECURITY|ALERTS|CONFIGURATION|COMPLIANCE|OPERATIONS|HTTP_READ, eventType (e.g. THRESHOLD_UPDATED),
    ///     action=AUTHENTICATE|READ|CREATE|UPDATE|DELETE, status=SUCCESS|UNAUTHORIZED|FORBIDDEN|FAILED, operatorId (user who acted)
    ///     and resource (fragment of the endpoint template). Plain reads (HTTP_READ) are hidden unless includeReads=true or
    ///     category=HTTP_READ.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogEntryResource>>> List(string storeId, [FromQuery] PageRequest paging,
        [FromQuery] string? from = null, [FromQuery] string? to = null, [FromQuery] string? action = null, [FromQuery] string? status = null,
        [FromQuery] string? operatorId = null, [FromQuery] string? resource = null, [FromQuery] string? category = null,
        [FromQuery] bool includeReads = false, [FromQuery] string? eventType = null)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try
        {
            return Ok(await service.Handle(new GetStoreAuditLogsQuery(actor.Id, storeId, from, to, action, status, paging.Page, paging.PageSize,
                operatorId, resource, category, includeReads, eventType), HttpContext.RequestAborted));
        }
        catch (AuditStoreNotFoundException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound)); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
