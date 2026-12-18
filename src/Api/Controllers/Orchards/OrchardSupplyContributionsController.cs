using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Application.Features.Fulfillment.Queries.GetOrchardContribution;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
public sealed class OrchardSupplyContributionsController : ApiControllerBase
{
    [HttpGet("/api/orchards/{orchardId:guid}/supply-contributions")]
    [ProducesResponseType<PaginatedList<OrchardSupplyContributionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(Guid orchardId, [FromQuery] Guid? itemId,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => HandleResult(await Sender.Send(new GetOrchardContributionQuery(orchardId, itemId, pageNumber, pageSize), ct));
}
