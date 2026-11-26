using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplementaryRequests;
using HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;
using HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequest;
using HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequests;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
public sealed class SupplementaryRequestsController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/items/{itemId:guid}/supplementary-requests")]
    [ProducesResponseType<SupplementaryBatchResultDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(Guid id, Guid itemId, CreateSupplementaryRequestsBody body, CancellationToken ct) =>
        HandleCreatedResult(await Sender.Send(new CreateSupplementaryRequestsCommand(id, itemId, body.Recipients,
            body.DeliveryDeadline, body.ResponseInformation, body.Notes), ct), "/api/supplementary-requests");

    [HttpGet("/api/supplementary-requests/{id:guid}")]
    [ProducesResponseType<SupplementaryRequestDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken ct) => HandleResult(await Sender.Send(new GetSupplementaryRequestQuery(id), ct));

    [HttpGet("/api/supplementary-requests")]
    [ProducesResponseType<PaginatedList<SupplementaryRequestDetailDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetSupplementaryRequestsQuery(pageNumber, pageSize), ct));
}

public sealed record CreateSupplementaryRequestsBody(IReadOnlyList<SupplementaryRecipient> Recipients,
    DateOnly? DeliveryDeadline, string ResponseInformation, string? Notes);
