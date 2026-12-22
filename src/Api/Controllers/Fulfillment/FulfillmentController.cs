using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentContributions;
using HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentSummary;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class FulfillmentController : ApiControllerBase
{
    [HttpGet("/api/output-contracts/{id:guid}/fulfillment")]
    [ProducesResponseType<PaginatedList<ContractFulfillmentContributionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetContributionsAsync(Guid id, [FromQuery] Guid? itemId,
        [FromQuery] Guid? orchardId, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => HandleResult(await Sender.Send(new GetFulfillmentContributionsQuery(id, itemId, orchardId, pageNumber, pageSize), ct));

    [HttpGet("/api/output-contracts/{id:guid}/fulfillment/summary")]
    [ProducesResponseType<FulfillmentSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSummaryAsync(Guid id, [FromQuery] Guid? itemId, CancellationToken ct)
        => HandleResult(await Sender.Send(new GetFulfillmentSummaryQuery(id, itemId), ct));
}
