using HQSCare.Api.Extensions;
using HQSCare.Api.Filters;
using HQSCare.Application.Features.WorkerPortal.Commands.BootstrapWorker;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateRejoinRequest;
using HQSCare.Application.Features.WorkerPortal.Commands.JoinWorkerTask;
using HQSCare.Application.Features.WorkerPortal.Commands.RedeemWorkerRecovery;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.PollWorkerRecovery;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

public sealed partial class WorkerPortalController
{
    [AllowAnonymous] // PUBLIC ENDPOINT
    [HttpPost("bootstrap", Name = "WorkerPortal_Bootstrap")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["invitationToken"])]
    [ProducesResponseType(typeof(WorkerBootstrapResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> BootstrapAsync(
        [FromBody] BootstrapWorkerPortalRequest request,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(new BootstrapWorkerCommand(request.InvitationToken ?? string.Empty), ct);
        return result.IsSuccess
            ? Ok(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerJoin)]
    [HttpPost("tasks/{id}/join", Name = "WorkerPortal_JoinTask")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["name", "phoneNumber"])]
    [ProducesResponseType(typeof(WorkerJoinSessionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(WorkerJoinSessionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(WorkerRecoveryReceiptResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> JoinTaskAsync(
        Guid id,
        [FromBody] JoinWorkerTaskRequest request,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(
            new JoinWorkerTaskCommand(id, request.Name ?? string.Empty, request.PhoneNumber ?? string.Empty),
            ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        return result.Value.Kind switch
        {
            WorkerJoinOutcomeKind.Created => Created($"/api/worker-portal/tasks/{id}", result.Value.Session),
            WorkerJoinOutcomeKind.ReplayedSession => Ok(result.Value.Session),
            WorkerJoinOutcomeKind.RecoveryPending => Accepted(result.Value.RecoveryReceipt),
            _ => Ok(result.Value.Session),
        };
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerJoin)]
    [HttpPost("tasks/{id}/rejoin-requests", Name = "WorkerPortal_CreateRejoinRequest")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["name", "phoneNumber"])]
    [ProducesResponseType(typeof(WorkerRecoveryReceiptResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CreateRejoinRequestAsync(
        Guid id,
        [FromBody] JoinWorkerTaskRequest request,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(
            new CreateRejoinRequestCommand(id, request.Name ?? string.Empty, request.PhoneNumber ?? string.Empty),
            ct);
        return result.IsSuccess
            ? Accepted(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerRecovery)]
    [HttpGet("tasks/{id}/rejoin-requests/{requestId}", Name = "WorkerPortal_GetRejoinRequestStatus")]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerRejoinStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetRejoinRequestStatusAsync(
        Guid id,
        Guid requestId,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(new PollWorkerRecoveryQuery(id, requestId), ct);
        return result.IsSuccess
            ? Ok(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerRecovery)]
    [HttpPost("tasks/{id}/rejoin-requests/{requestId}/redeem", Name = "WorkerPortal_RedeemRejoinRequest")]
    [StrictWorkerPortalJson(AllowBody = false, DisallowNonEmptyBody = true)]
    [ProducesResponseType(typeof(WorkerJoinSessionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(WorkerJoinSessionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RedeemRejoinRequestAsync(
        Guid id,
        Guid requestId,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(new RedeemWorkerRecoveryCommand(id, requestId, HasNonEmptyBody: false), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        return result.Value.IsReplay
            ? Ok(result.Value.Session)
            : Created($"/api/worker-portal/tasks/{id}", result.Value.Session);
    }
}
