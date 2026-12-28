using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests.Commands.ChangeSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.CloseSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.DeleteSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.PublishSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequests;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
public sealed class SupplyRequestsController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/supply-requests")]
    [ProducesResponseType<SupplyRequestMutationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(Guid id, CreateSupplyRequestBody body, CancellationToken ct)
    {
        var result = await Sender.Send(new CreateSupplyRequestCommand(id, body.RequestCode, body.Notes, body.Items), ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/supply-requests/{result.Value.Id}" : null);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/supply-requests/{id:guid}/publish")]
    [ProducesResponseType<SupplyRequestMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PublishAsync(Guid id, PublishSupplyRequestBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new PublishSupplyRequestCommand(id, body.RowVersion), ct));

    // UC-024 6.1/6.2 (GBR-123): extend deadlines, raise or (without active commitments) lower quantities, change criteria or price.
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/supply-requests/{id:guid}/changes")]
    [ProducesResponseType<SupplyRequestMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeAsync(Guid id, ChangeSupplyRequestBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ChangeSupplyRequestCommand(id, body.RowVersion, body.Reason, body.Items), ct));

    // UC-024 6.3: close a published supply request early; commitments and allocations stay.
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/supply-requests/{id:guid}/close")]
    [ProducesResponseType<SupplyRequestMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CloseAsync(Guid id, CloseSupplyRequestBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CloseSupplyRequestCommand(id, body.RowVersion, body.Reason), ct));

    // UC-024 4.2: remove a draft; a published request is closed instead.
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpDelete("/api/supply-requests/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(Guid id, [FromQuery] string? rowVersion, CancellationToken ct)
    {
        var result = await Sender.Send(new DeleteSupplyRequestCommand(id, rowVersion), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPut("/api/supply-requests/{id:guid}")]
    [ProducesResponseType<SupplyRequestMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAsync(Guid id, UpdateSupplyRequestBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new UpdateSupplyRequestCommand(id, body.RowVersion, body.Notes, body.Items, body.RemovedItemIds), ct));

    [HttpGet("/api/supply-requests/{id:guid}")]
    [ProducesResponseType<SupplyRequestDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetSupplyRequestQuery(id), ct));

    [HttpGet("/api/supply-requests")]
    [ProducesResponseType<PaginatedList<SupplyRequestDetailResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync([FromQuery] SupplyRequestStatus? status,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetSupplyRequestsQuery(status, pageNumber, pageSize), ct));
}
