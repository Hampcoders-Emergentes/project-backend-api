using Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;
namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces;

[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}/areas/{areaId}/equipment/{equipmentId}/alerts")]
public sealed class EquipmentAlertsController(AlertService alerts) : ControllerBase
{
    [HttpGet]
    public Task<ActionResult<PagedResult<AlertResource>>> List(string storeId, string areaId, string equipmentId,
        [FromQuery] string? status = null, [FromQuery] string? severity = null, [FromQuery] PageRequest? paging = null,
        [FromQuery] string? from = null, [FromQuery] string? to = null) =>
        Execute(storeId, areaId, equipmentId, scope => alerts.List(scope, status, severity, (paging ??= new()).Page, paging.PageSize, HttpContext.RequestAborted, from, to));
    [HttpGet("{alertId}")]
    public Task<ActionResult<AlertResource>> Get(string storeId, string areaId, string equipmentId, string alertId) =>
        Execute(storeId, areaId, equipmentId, scope => alerts.Get(scope, alertId, HttpContext.RequestAborted));
    [HttpPost("{alertId}/acknowledgement")]
    public Task<ActionResult<AlertResource>> Acknowledge(string storeId, string areaId, string equipmentId, string alertId) =>
        Execute(storeId, areaId, equipmentId, scope => alerts.Acknowledge(scope, alertId, HttpContext.RequestAborted));
    private async Task<ActionResult<T>> Execute<T>(string storeId, string areaId, string equipmentId, Func<AlertScope, Task<T>> action)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { return Ok(await action(new(actor.Id, storeId, areaId, equipmentId))); }
        catch (HierarchyNotFoundException notFound) { return NotFound(ErrorBodies.Coded("Resource not found.", notFound.ErrorCode)); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
