using HQSCare.Application.Features.OperationalCostSummaries.Contracts;
using HQSCare.Application.Features.OperationalCostSummaries.Queries.GetOperationalCostSummary;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HQSCare.Application.Features.OperationalCostSummaries.Common;

namespace HQSCare.Api.Controllers;

// Operational cost summaries are private to the orchard owner (UC-076, GBR-102): the role gate admits only Orchard Owners, and
// the query handler checks that the orchard belongs to the caller and target belongs to the orchard, answering 404 otherwise.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/operational-cost-summary")]
public sealed class OperationalCostSummaryController : ApiControllerBase
{
    [HttpGet(Name = "OperationalCostSummary_Get")]
    [ProducesResponseType(typeof(OperationalCostSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] CostSummaryScope? scope = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] Guid? targetId = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new GetOperationalCostSummaryQuery(orchardId, scope, fromDate, toDate, targetId, pageNumber, pageSize);
        return HandleResult(await Sender.Send(query, ct));
    }
}
