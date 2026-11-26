using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using System.Net.Mime;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Application.Time;
using Microsoft.AspNetCore.Mvc;
using HumanAuthorize = Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes.AuthorizeAttribute;
namespace Hampcoders.Electrolink.API.Analytics.Interfaces.REST;

/// <summary>Consumption and cost of two periods compared (US25).</summary>
[ApiController, HumanAuthorize]
[Route("api/v1/stores/{storeId}")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class StoreConsumptionComparisonController(EnergyInsightsQueryService insights) : ControllerBase
{
    /// <summary>
    ///     kWh and cost of period 2 compared with period 1 (baseline). Each period is [from, to) with explicit offsets and
    ///     at most 31 days; percentages are (period2 - period1) / period1.
    /// </summary>
    [HttpGet("analytics/comparison")]
    public Task<ActionResult<ConsumptionComparisonResource>> Compare(string storeId, [FromQuery] string? period1From, [FromQuery] string? period1To,
        [FromQuery] string? period2From, [FromQuery] string? period2To) =>
        Execute(actor =>
        {
            var p1 = ExplicitUtcInterval.Parse(period1From, period1To);
            var p2 = ExplicitUtcInterval.Parse(period2From, period2To);
            return insights.Handle(new CompareConsumptionPeriodsQuery(actor.Id, storeId, p1.FromUtc, p1.ToUtc, p2.FromUtc, p2.ToUtc), HttpContext.RequestAborted);
        });

    private async Task<ActionResult<T>> Execute<T>(Func<User, Task<T>> action)
    {
        if (HttpContext.Items["User"] is not User actor) return Unauthorized();
        try { return Ok(await action(actor)); }
        catch (StoreNotAccessibleException) { return NotFound(ErrorBodies.Coded("Resource not found.", ErrorCodes.StoreNotFound)); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
    }
}
