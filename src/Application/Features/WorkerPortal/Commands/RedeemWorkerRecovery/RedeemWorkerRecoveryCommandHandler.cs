using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Commands.RedeemWorkerRecovery;

internal sealed class RedeemWorkerRecoveryCommandHandler(
    ICareTaskRepository careTaskRepository,
    IWorkerRepository workerRepository,
    IWorkerSecurityRepository securityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerTokenIssuer tokenIssuer,
    IWorkerPortalCoordinator coordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<RedeemWorkerRecoveryCommand, Result<RedeemWorkerRecoveryResult>>
{
    public async Task<Result<RedeemWorkerRecoveryResult>> Handle(
        RedeemWorkerRecoveryCommand request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerRecoveryActorContext recoveryActor)
        {
            return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.CredentialRejected);
        }

        var utcNow = timeProvider.GetUtcNow();
        var preSession = await securityRepository.GetSessionByIdAsync(recoveryActor.SessionId, cancellationToken);
        var preRoot = await securityRepository.GetSecurityRootAsync(cancellationToken);
        var preState = await securityRepository.GetTaskSecurityStateAsync(recoveryActor.TaskId, cancellationToken);
        var preTask = await careTaskRepository.GetByIdAsync(recoveryActor.TaskId, cancellationToken);

        if (!IsRecoveryCredentialValid(preSession, preTask, preState, preRoot, recoveryActor, utcNow))
        {
            return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.CredentialRejected);
        }

        if (request.TaskId != recoveryActor.TaskId)
        {
            return Result.Failure<RedeemWorkerRecoveryResult>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (request.RequestId != recoveryActor.RequestId)
        {
            return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.RequestNotFound);
        }

        if (rateLimiter is not null)
        {
            var rl = await rateLimiter.CheckAndConsumeRecoveryRedeemAsync(
                recoveryActor.SessionId,
                recoveryActor.TaskId,
                cancellationToken);
            if (rl.IsFailure)
            {
                return Result.Failure<RedeemWorkerRecoveryResult>(rl.Error);
            }
        }

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, recoveryActor.TaskId)],
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var recoverySession = await securityRepository.GetSessionByIdAsync(recoveryActor.SessionId, ct);
                var root = await securityRepository.GetSecurityRootAsync(ct);
                var state = await securityRepository.GetTaskSecurityStateAsync(recoveryActor.TaskId, ct);
                var task = await careTaskRepository.GetWithDetailsByIdAsync(recoveryActor.TaskId, ct);

                if (!IsRecoveryCredentialValid(recoverySession, task, state, root, recoveryActor, now))
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.CredentialRejected);
                }

                var rejoinRequest = await securityRepository.GetRejoinRequestByIdAsync(task!.Id, request.RequestId, ct);
                if (rejoinRequest is null)
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.RequestNotFound);
                }

                if (rejoinRequest.InvitationGeneration != state!.InvitationGeneration
                    || !string.Equals(rejoinRequest.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal)
                    || rejoinRequest.State == WorkerRejoinRequestState.Invalidated)
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.CredentialRejected);
                }

                if (rejoinRequest.State == WorkerRejoinRequestState.Redeemed
                    && rejoinRequest.RedeemedSessionId.HasValue
                    && now < rejoinRequest.ExpiresAt)
                {
                    var redeemedSession = await securityRepository.GetSessionByIdAsync(
                        rejoinRequest.RedeemedSessionId.Value,
                        ct);
                    if (redeemedSession is null
                        || redeemedSession.State != WorkerSessionState.Active
                        || redeemedSession.WorkerId is null
                        || redeemedSession.CareTaskWorkerId is null
                        || now >= redeemedSession.ExpiresAt)
                    {
                        return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.CredentialRejected);
                    }

                    var materialized = tokenIssuer.MaterializeWorkerTaskToken(
                        redeemedSession.WorkerId.Value,
                        redeemedSession.Id,
                        task.Id,
                        state.InvitationGeneration,
                        root.RestoreEpoch,
                        redeemedSession.IssuedKid,
                        redeemedSession.Jti,
                        redeemedSession.IssuedAt,
                        redeemedSession.ExpiresAt);

                    return Result.Success(new RedeemWorkerRecoveryResult(
                        IsReplay: true,
                        new WorkerJoinSessionResponse(
                            task.Id,
                            redeemedSession.WorkerId.Value,
                            redeemedSession.CareTaskWorkerId.Value,
                            materialized.AccessToken,
                            "Bearer",
                            redeemedSession.ExpiresAt)));
                }

                if (rejoinRequest.State == WorkerRejoinRequestState.Pending)
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(
                        now >= rejoinRequest.ExpiresAt ? WorkerPortalErrors.RequestExpired : WorkerPortalErrors.RejoinNotReady);
                }

                if (rejoinRequest.State == WorkerRejoinRequestState.Denied)
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.RejoinDenied);
                }

                if (rejoinRequest.State == WorkerRejoinRequestState.Expired || now >= rejoinRequest.ExpiresAt)
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.RequestExpired);
                }

                if (rejoinRequest.State != WorkerRejoinRequestState.Approved || !rejoinRequest.SelectedWorkerId.HasValue)
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.RejoinNotReady);
                }

                if (!WorkerAssignmentPolicy.Allows(task!, rejoinRequest.RequestedPhone, rejoinRequest.SelectedWorkerId))
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerPortalErrors.TaskAlreadyAssigned);
                }

                var selectedWorker = await workerRepository.GetByIdAsync(rejoinRequest.SelectedWorkerId.Value, ct);
                if (selectedWorker is null || selectedWorker.MemberOrchardId != task.MemberOrchardId)
                {
                    return Result.Failure<RedeemWorkerRecoveryResult>(WorkerErrors.NotFound(rejoinRequest.SelectedWorkerId.Value));
                }

                await securityRepository.RevokeWorkerTaskSessionsForWorkerAsync(
                    task.Id,
                    selectedWorker.Id,
                    now,
                    "RejoinRedeemed",
                    ct);

                await securityRepository.InvalidateCompetingApprovedGrantsAsync(
                    task.Id,
                    state.InvitationGeneration,
                    selectedWorker.Id,
                    rejoinRequest.Id,
                    now,
                    ct);

                var participant = task.AssignedWorkers.FirstOrDefault(w => w.WorkerId == selectedWorker.Id);
                if (participant is null)
                {
                    var joinResult = task.JoinWorker(selectedWorker, now);
                    if (joinResult.IsFailure)
                    {
                        return Result.Failure<RedeemWorkerRecoveryResult>(joinResult.Error);
                    }

                    participant = joinResult.Value;
                }

                var newTaskSessionId = Guid.NewGuid();
                var issuedTask = tokenIssuer.IssueWorkerTaskToken(
                    selectedWorker.Id,
                    newTaskSessionId,
                    task.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch);

                var newTaskSession = WorkerPortalSession.CreateWorkerTask(
                    newTaskSessionId,
                    task.Id,
                    selectedWorker.Id,
                    participant.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch,
                    issuedTask.Kid,
                    issuedTask.Jti,
                    now,
                    issuedTask.ExpiresAt);

                await securityRepository.AddSessionAsync(newTaskSession, ct);
                rejoinRequest.Redeem(newTaskSession.Id, now);
                recoverySession!.MarkConsumedSession(newTaskSession.Id, now);

                var audit = ChangeHistory.Create(
                    entityType: "WorkerRejoinRequest",
                    entityId: rejoinRequest.Id,
                    action: "Update",
                    changedFields: "State,RedeemedSessionId",
                    oldValues: JsonSerializer.Serialize(new { State = nameof(WorkerRejoinRequestState.Approved) }),
                    newValues: JsonSerializer.Serialize(new { State = nameof(WorkerRejoinRequestState.Redeemed), WorkerId = selectedWorker.Id }),
                    reason: null,
                    changedBy: null,
                    actorType: ActorType.WorkerToken,
                    changedAt: now,
                    clientIp: clientIpProvider.ClientIp);

                await changeHistoryRepository.AddAsync(audit, ct);

                return Result.Success(new RedeemWorkerRecoveryResult(
                    IsReplay: false,
                    new WorkerJoinSessionResponse(
                        task.Id,
                        selectedWorker.Id,
                        participant.Id,
                        issuedTask.AccessToken,
                        "Bearer",
                        issuedTask.ExpiresAt)));
            },
            cancellationToken);
    }

    private static bool IsRecoveryCredentialValid(
        WorkerPortalSession? session,
        CareTask? task,
        WorkerTaskSecurityState? state,
        WorkerSecurityRoot root,
        WorkerRecoveryActorContext actor,
        DateTimeOffset now)
    {
        if (session is null
            || session.Purpose != WorkerPortalPurpose.WorkerRecovery
            || session.CareTaskId != actor.TaskId
            || session.InvitationGeneration != actor.Generation
            || !string.Equals(session.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
        {
            return false;
        }

        if (session.State is WorkerSessionState.Revoked or WorkerSessionState.Invalidated or WorkerSessionState.Expired
            || now >= session.ExpiresAt)
        {
            return false;
        }

        return WorkerInvitationCredentialPolicy.IsInvitationAvailable(task, state, actor.Generation, root.RestoreEpoch);
    }
}
