using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Application.Features.Commitments.Queries.GetCommitmentSummary;
using HQSCare.Application.Features.Commitments.Queries.GetContractCommitments;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class ContractCommitmentsController : ApiControllerBase
{
    [HttpGet("/api/output-contracts/{id:guid}/commitments")]
    [ProducesResponseType<PaginatedList<OrchardCommitmentDetailResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(Guid id, [FromQuery] Guid? itemId, [FromQuery] Guid? orchardId,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetContractCommitmentsQuery(id, itemId, orchardId, pageNumber, pageSize), ct));

    [HttpGet("/api/output-contracts/{id:guid}/commitments/summary")]
    [ProducesResponseType<ContractCommitmentSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSummaryAsync(Guid id, [FromQuery] Guid? itemId, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetCommitmentSummaryQuery(id, itemId), ct));
}
