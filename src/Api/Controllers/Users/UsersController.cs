using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;
using HQSCare.Application.Features.Users.Commands.RequestOrchardOwnerEmailChange;
using HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;
using HQSCare.Application.Features.Users.Commands.ToggleOrchardOwnerStatus;
using HQSCare.Application.Features.Users.Commands.UnlockOrchardOwner;
using HQSCare.Application.Features.Users.Commands.UpdateOrchardOwner;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Application.Features.Users.Queries.GetOrchardOwnerById;
using HQSCare.Application.Features.Users.Queries.GetOrchardOwnersPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class UsersController : ApiControllerBase
{
    [HttpPost("/api/orchard-owners")]
    [ProducesResponseType(typeof(CreateOrchardOwnerResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateOrchardOwnerAsync(
        [FromBody] CreateOrchardOwnerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateOrchardOwnerCommand(
                request.Username,
                request.Email,
                request.FullName,
                request.PhoneNumber,
                request.InitialPassword),
            cancellationToken);
        var location = result.IsSuccess ? $"/api/orchard-owners/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet("/api/orchard-owners/{id:guid}")]
    [ProducesResponseType(typeof(OrchardOwnerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrchardOwnerByIdAsync(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrchardOwnerByIdQuery(id), cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("/api/orchard-owners")]
    [ProducesResponseType(typeof(PaginatedList<OrchardOwnerResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOrchardOwnersPagedAsync(
        [FromQuery] GetOrchardOwnersPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("/api/orchard-owners/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateOrchardOwnerAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateOrchardOwnerRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateOrchardOwnerCommand(
            id,
            request.FullName,
            request.PhoneNumber,
            request.RowVersion ?? []);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("/api/orchard-owners/{id:guid}/email-change")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestOrchardOwnerEmailChangeAsync(
        [FromRoute] Guid id,
        [FromBody] RequestOrchardOwnerEmailChangeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new RequestOrchardOwnerEmailChangeCommand(
            id, request.Email, request.Reason, request.RowVersion ?? []), cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("/api/orchard-owners/{id:guid}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ToggleOrchardOwnerStatusAsync(
        [FromRoute] Guid id,
        [FromBody] ToggleOrchardOwnerStatusRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            id,
            request.IsActive,
            request.Reason,
            request.RowVersion ?? []);
        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("/api/orchard-owners/{id:guid}/reset-access")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ResetOrchardOwnerAccessAsync(
        [FromRoute] Guid id,
        [FromBody] ResetOrchardOwnerAccessRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ResetOrchardOwnerAccessCommand(
            id, request.IdentityVerified, request.Reason, request.RowVersion ?? []), cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("/api/orchard-owners/{id:guid}/unlock")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UnlockOrchardOwnerAsync(
        [FromRoute] Guid id,
        [FromBody] UnlockOrchardOwnerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new UnlockOrchardOwnerCommand(id, request.Reason), cancellationToken);
        return HandleResult(result);
    }

}
