using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.PollWorkerRecovery;

internal sealed class PollWorkerRecoveryQueryHandler(
    IWorkerSecurityRepository securityRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<PollWorkerRecoveryQuery, Result<WorkerRejoinStatusResponseDto>>
{
    public async Task<Result<WorkerRejoinStatusResponseDto>> Handle(
        PollWorkerRecoveryQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerRecoveryActorContext recoveryActor)
        {
            return Result.Failure<WorkerRejoinStatusResponseDto>(WorkerPortalErrors.CredentialRejected);
        }

        var utcNow = timeProvider.GetUtcNow();
        var session = await securityRepository.GetSessionByIdAsync(recoveryActor.SessionId, cancellationToken);
        var root = await securityRepository.GetSecurityRootAsync(cancellationToken);
        var state = await securityRepository.GetTaskSecurityStateAsync(recoveryActor.TaskId, cancellationToken);

        if (session is null
            || session.Purpose != WorkerPortalPurpose.WorkerRecovery
            || session.CareTaskId != recoveryActor.TaskId
            || session.InvitationGeneration != recoveryActor.Generation
            || !string.Equals(session.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal)
            || session.State is WorkerSessionState.Revoked or WorkerSessionState.Invalidated or WorkerSessionState.Expired
            || utcNow >= session.ExpiresAt
            || state is null
            || state.IsClosed
            || state.InvitationGeneration != recoveryActor.Generation
            || !string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
        {
            return Result.Failure<WorkerRejoinStatusResponseDto>(WorkerPortalErrors.CredentialRejected);
        }

        if (request.TaskId != recoveryActor.TaskId)
        {
            return Result.Failure<WorkerRejoinStatusResponseDto>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (request.RequestId != recoveryActor.RequestId)
        {
            return Result.Failure<WorkerRejoinStatusResponseDto>(WorkerPortalErrors.RequestNotFound);
        }

        if (rateLimiter is not null)
        {
            var rl = await rateLimiter.CheckAndConsumeRecoveryPollAsync(
                recoveryActor.SessionId,
                recoveryActor.TaskId,
                cancellationToken);
            if (rl.IsFailure)
            {
                return Result.Failure<WorkerRejoinStatusResponseDto>(rl.Error);
            }
        }

        var rejoinRequest = await securityRepository.GetRejoinRequestByIdAsync(
            request.TaskId,
            request.RequestId,
            cancellationToken);
        if (rejoinRequest is null)
        {
            return Result.Failure<WorkerRejoinStatusResponseDto>(WorkerPortalErrors.RequestNotFound);
        }

        if (rejoinRequest.InvitationGeneration != recoveryActor.Generation
            || !string.Equals(rejoinRequest.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal)
            || rejoinRequest.State == WorkerRejoinRequestState.Invalidated)
        {
            return Result.Failure<WorkerRejoinStatusResponseDto>(WorkerPortalErrors.CredentialRejected);
        }

        return Result.Success(new WorkerRejoinStatusResponseDto(
            rejoinRequest.Id,
            rejoinRequest.State.ToString(),
            rejoinRequest.ExpiresAt));
    }
}
