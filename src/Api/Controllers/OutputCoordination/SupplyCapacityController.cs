using HQSCare.Application.Features.SupplyCapacity.Contracts;
using HQSCare.Application.Features.SupplyCapacity.Queries.GetSupplyCapacity;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// AMENDMENT-v0.9 §6 (UC-100): what member orchards can still supply, by month.
[Authorize]
public sealed class SupplyCapacityController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("/api/supply-capacity")]
    [ProducesResponseType<SupplyCapacityResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAsync([FromQuery] Guid fruitTypeId, [FromQuery] Guid? varietyId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetSupplyCapacityQuery(fruitTypeId, varietyId, from, to), ct));
}
