using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardStatus;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Application.Features.MemberOrchards.Queries.GetAvailableOrchards;
using HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;
using HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardsPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class MemberOrchardsController : ApiControllerBase
{
    [HttpGet("~/api/member-orchards/available")]
    [ProducesResponseType(typeof(PaginatedList<MemberOrchardResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAvailableAsync(
        [FromQuery] GetAvailableOrchardsQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("~/api/member-orchards")]
    [ProducesResponseType(typeof(PaginatedList<MemberOrchardDetailResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] GetMemberOrchardsPagedQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("~/api/member-orchards/{id:guid}")]
    [ProducesResponseType(typeof(MemberOrchardDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMemberOrchardByIdAsync(
        [FromRoute] Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMemberOrchardByIdQuery(id), cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("~/api/member-orchards/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateInformationAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateMemberOrchardInformationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new UpdateMemberOrchardInformationCommand(
            id, request.OrchardName, request.Address, request.ApproximateArea,
            request.ContactInformation, request.RowVersion, request.BoundaryModificationRequested), cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("~/api/member-orchards/{id:guid}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateStatusAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateMemberOrchardStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new UpdateMemberOrchardStatusCommand(id, request.IsActive, request.RowVersion, request.Reason),
            cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("~/api/member-orchards-register")]
    [ProducesResponseType(typeof(RegisterMemberOrchardResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RegisterMemberOrchardAsync(
        [FromBody] RegisterMemberOrchardRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new RegisterMemberOrchardCommand(
                request.OrchardName,
                request.Address,
                request.ApproximateArea,
                request.ContactInformation,
                request.TargetOwnerId),
            cancellationToken);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        return HandleCreatedResult(result, $"/api/member-orchards/{result.Value.Id}");
    }
}
