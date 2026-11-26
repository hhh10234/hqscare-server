using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Commands.JoinWorkerTask;

internal sealed class JoinWorkerTaskCommandHandler(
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
    : IRequestHandler<JoinWorkerTaskCommand, Result<JoinWorkerTaskResult>>
{
    public async Task<Result<JoinWorkerTaskResult>> Handle(
        JoinWorkerTaskCommand request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerJoinActorContext joinActor)
        {
            return Result.Failure<JoinWorkerTaskResult>(WorkerPortalErrors.CredentialRejected);
        }

        var utcNow = timeProvider.GetUtcNow();
        var preSession = await securityRepository.GetSessionByIdAsync(joinActor.SessionId, cancellationToken);
        var preRoot = await securityRepository.GetSecurityRootAsync(cancellationToken);
        var preState = await securityRepository.GetTaskSecurityStateAsync(joinActor.TaskId, cancellationToken);
        var preTask = await careTaskRepository.GetByIdAsync(joinActor.TaskId, cancellationToken);

        if (!IsBootstrapCredentialValid(preSession, preTask, preState, preRoot, joinActor, utcNow))
        {
            return Result.Failure<JoinWorkerTaskResult>(WorkerPortalErrors.CredentialRejected);
        }

        if (request.TaskId != joinActor.TaskId)
        {
            return Result.Failure<JoinWorkerTaskResult>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (rateLimiter is not null)
        {
            var rl = await rateLimiter.CheckAndConsumeJoinOrRejoinAsync(
                clientIpProvider.ClientIp ?? "unknown",
                joinActor.SessionId,
                joinActor.TaskId,
                cancellationToken);
            if (rl.IsFailure)
            {
                return Result.Failure<JoinWorkerTaskResult>(rl.Error);
            }
        }

        var trimmedName = request.Name.Trim();
        var trimmedPhone = request.PhoneNumber.Trim();

        return await coordinator.ExecuteAsync(
            [
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, joinActor.TaskId),
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.WorkerRegistry, preTask!.MemberOrchardId)
            ],
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var bootstrapSession = await securityRepository.GetSessionByIdAsync(joinActor.SessionId, ct);
                var root = await securityRepository.GetSecurityRootAsync(ct);
                var state = await securityRepository.GetTaskSecurityStateAsync(joinActor.TaskId, ct);
                var task = await careTaskRepository.GetWithDetailsByIdAsync(joinActor.TaskId, ct);

                if (!IsBootstrapCredentialValid(bootstrapSession, task, state, root, joinActor, now))
                {
                    return Result.Failure<JoinWorkerTaskResult>(WorkerPortalErrors.CredentialRejected);
                }

                if (bootstrapSession!.AttemptMode is not null)
                {
                    if (bootstrapSession.AttemptMode != WorkerAttemptMode.Join
                        || !string.Equals(bootstrapSession.CanonicalName, trimmedName, StringComparison.Ordinal)
                        || !string.Equals(bootstrapSession.CanonicalPhoneNumber, trimmedPhone, StringComparison.Ordinal))
                    {
                        return Result.Failure<JoinWorkerTaskResult>(WorkerPortalErrors.JoinIntentMismatch);
                    }

                    if (bootstrapSession.OutcomeKind == WorkerOutcomeKind.SessionCommitted
                        && bootstrapSession.OutcomeTargetId.HasValue)
                    {
                        var existingTaskSession = await securityRepository.GetSessionByIdAsync(
                            bootstrapSession.OutcomeTargetId.Value,
                            ct);
                        if (existingTaskSession is null
                            || existingTaskSession.State != WorkerSessionState.Active
                            || existingTaskSession.WorkerId is null
                            || existingTaskSession.CareTaskWorkerId is null
                            || now >= existingTaskSession.ExpiresAt)
                        {
                            return Result.Failure<JoinWorkerTaskResult>(WorkerPortalErrors.CredentialRejected);
                        }

                        var materialized = tokenIssuer.MaterializeWorkerTaskToken(
                            existingTaskSession.WorkerId.Value,
                            existingTaskSession.Id,
                            task!.Id,
                            state!.InvitationGeneration,
                            root.RestoreEpoch,
                            existingTaskSession.IssuedKid,
                            existingTaskSession.Jti,
                            existingTaskSession.IssuedAt,
                            existingTaskSession.ExpiresAt);

                        return Result.Success(new JoinWorkerTaskResult(
                            WorkerJoinOutcomeKind.ReplayedSession,
                            new WorkerJoinSessionDto(
                                task.Id,
                                existingTaskSession.WorkerId.Value,
                                existingTaskSession.CareTaskWorkerId.Value,
                                materialized.AccessToken,
                                "Bearer",
                                existingTaskSession.ExpiresAt),
                            RecoveryReceipt: null));
                    }

                    if (bootstrapSession.OutcomeKind == WorkerOutcomeKind.RecoveryPending
                        && bootstrapSession.OutcomeTargetId.HasValue)
                    {
                        var existingRequest = await securityRepository.GetRejoinRequestByIdAsync(
                            task!.Id,
                            bootstrapSession.OutcomeTargetId.Value,
                            ct);
                        if (existingRequest is null
                            || existingRequest.State is WorkerRejoinRequestState.Invalidated or WorkerRejoinRequestState.Expired
                            || now >= existingRequest.ExpiresAt)
                        {
                            return Result.Failure<JoinWorkerTaskResult>(WorkerPortalErrors.CredentialRejected);
                        }

                        var recSessionId = existingRequest.RecoverySessionId ?? existingRequest.Id;
                        var materializedRec = tokenIssuer.MaterializeWorkerRecoveryToken(
                            recSessionId,
                            existingRequest.Id,
                            task.Id,
                            state!.InvitationGeneration,
                            root.RestoreEpoch,
                            existingRequest.IssuedRecoveryKid,
                            existingRequest.RecoveryJti,
                            existingRequest.CreatedAt,
                            existingRequest.ExpiresAt);

                        return Result.Success(new JoinWorkerTaskResult(
                            WorkerJoinOutcomeKind.RecoveryPending,
                            Session: null,
                            RecoveryReceipt: new WorkerRecoveryReceiptDto(
                                existingRequest.Id,
                                existingRequest.State.ToString(),
                                materializedRec.AccessToken,
                                "Bearer",
                                existingRequest.ExpiresAt,
                                $"/api/worker-portal/tasks/{task.Id}/rejoin-requests/{existingRequest.Id}")));
                    }
                }

                var activeHold = await securityRepository.GetActiveReservationByBootstrapSidAsync(
                    task!.Id,
                    bootstrapSession.Id,
                    now,
                    ct);
                if (activeHold is not null)
                {
                    return Result.Failure<JoinWorkerTaskResult>(WorkerPortalErrors.AdmissionRequiresExplicitRejoin);
                }

                var existingWorker = await workerRepository.GetByPhoneNumberAsync(
                    task.MemberOrchardId,
                    trimmedPhone,
                    ct);

                if (existingWorker is null)
                {
                    var workerResult = Worker.Create(task.MemberOrchardId, trimmedName, trimmedPhone, now);
                    if (workerResult.IsFailure)
                    {
                        return Result.Failure<JoinWorkerTaskResult>(workerResult.Error);
                    }

                    var newWorker = workerResult.Value;
                    await workerRepository.AddAsync(newWorker, ct);

                    var joinTaskResult = task.JoinWorker(newWorker, now);
                    if (joinTaskResult.IsFailure)
                    {
                        return Result.Failure<JoinWorkerTaskResult>(joinTaskResult.Error);
                    }

                    var participant = joinTaskResult.Value;
                    var taskSessionId = Guid.NewGuid();
                    var issuedTaskToken = tokenIssuer.IssueWorkerTaskToken(
                        newWorker.Id,
                        taskSessionId,
                        task.Id,
                        state!.InvitationGeneration,
                        root.RestoreEpoch);

                    var taskSession = WorkerPortalSession.CreateWorkerTask(
                        taskSessionId,
                        task.Id,
                        newWorker.Id,
                        participant.Id,
                        state.InvitationGeneration,
                        root.RestoreEpoch,
                        issuedTaskToken.Kid,
                        issuedTaskToken.Jti,
                        now,
                        issuedTaskToken.ExpiresAt);

                    await securityRepository.AddSessionAsync(taskSession, ct);
                    bootstrapSession.RecordAttemptIntent(WorkerAttemptMode.Join, trimmedName, trimmedPhone);
                    bootstrapSession.MarkConsumedSession(taskSession.Id, now);

                    var audit = ChangeHistory.Create(
                        entityType: "CareTaskWorker",
                        entityId: participant.Id,
                        action: "Create",
                        changedFields: "CareTaskId,WorkerId",
                        oldValues: null,
                        newValues: JsonSerializer.Serialize(new { CareTaskId = task.Id, WorkerId = newWorker.Id }),
                        reason: null,
                        changedBy: null,
                        actorType: ActorType.WorkerToken,
                        changedAt: now,
                        clientIp: clientIpProvider.ClientIp);

                    await changeHistoryRepository.AddAsync(audit, ct);

                    return Result.Success(new JoinWorkerTaskResult(
                        WorkerJoinOutcomeKind.Created,
                        new WorkerJoinSessionDto(
                            task.Id,
                            newWorker.Id,
                            participant.Id,
                            issuedTaskToken.AccessToken,
                            "Bearer",
                            issuedTaskToken.ExpiresAt),
                        RecoveryReceipt: null));
                }

                // Collision on (MemberOrchardId, PhoneNumber): enforce 2+1 public recovery ceiling without altering Worker PII
                var activePublicCount = await securityRepository.CountActivePublicRecoveryOccupancyAsync(
                    task.Id,
                    state!.InvitationGeneration,
                    now,
                    ct);
                if (activePublicCount >= 2)
                {
                    return Result.Failure<JoinWorkerTaskResult>(new WorkerPortalRateLimitRejectedError(60));
                }

                var rejoinRequestId = Guid.NewGuid();
                var recoverySessionId = Guid.NewGuid();
                var issuedRecovery = tokenIssuer.IssueWorkerRecoveryToken(
                    recoverySessionId,
                    rejoinRequestId,
                    task.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch);

                var rejoinRequest = WorkerRejoinRequest.Create(
                    rejoinRequestId,
                    task.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch,
                    bootstrapSession.Id,
                    WorkerSeatClass.Public,
                    reservationId: null,
                    trimmedName,
                    trimmedPhone,
                    issuedRecovery.Kid,
                    issuedRecovery.Jti,
                    now,
                    issuedRecovery.ExpiresAt);
                rejoinRequest.AttachRecoverySession(recoverySessionId);

                var recoverySession = WorkerPortalSession.CreateWorkerRecovery(
                    recoverySessionId,
                    task.Id,
                    rejoinRequestId,
                    state.InvitationGeneration,
                    root.RestoreEpoch,
                    issuedRecovery.Kid,
                    issuedRecovery.Jti,
                    now,
                    issuedRecovery.ExpiresAt);

                await securityRepository.AddRejoinRequestAsync(rejoinRequest, ct);
                await securityRepository.AddSessionAsync(recoverySession, ct);
                bootstrapSession.RecordAttemptIntent(WorkerAttemptMode.Join, trimmedName, trimmedPhone);
                bootstrapSession.MarkConsumedRecovery(rejoinRequestId, now);

                var collisionAudit = ChangeHistory.Create(
                    entityType: "WorkerRejoinRequest",
                    entityId: rejoinRequestId,
                    action: "Create",
                    changedFields: "SeatClass,State",
                    oldValues: null,
                    newValues: JsonSerializer.Serialize(new { SeatClass = nameof(WorkerSeatClass.Public), State = nameof(WorkerRejoinRequestState.Pending) }),
                    reason: null,
                    changedBy: null,
                    actorType: ActorType.WorkerToken,
                    changedAt: now,
                    clientIp: clientIpProvider.ClientIp);

                await changeHistoryRepository.AddAsync(collisionAudit, ct);

                return Result.Success(new JoinWorkerTaskResult(
                    WorkerJoinOutcomeKind.RecoveryPending,
                    Session: null,
                    RecoveryReceipt: new WorkerRecoveryReceiptDto(
                        rejoinRequestId,
                        nameof(WorkerRejoinRequestState.Pending),
                        issuedRecovery.AccessToken,
                        "Bearer",
                        issuedRecovery.ExpiresAt,
                        $"/api/worker-portal/tasks/{task.Id}/rejoin-requests/{rejoinRequestId}")));
            },
            cancellationToken);
    }

    private static bool IsBootstrapCredentialValid(
        WorkerPortalSession? session,
        CareTask? task,
        WorkerTaskSecurityState? state,
        WorkerSecurityRoot root,
        WorkerJoinActorContext actor,
        DateTimeOffset now)
    {
        if (session is null
            || session.Purpose != WorkerPortalPurpose.WorkerJoin
            || session.CareTaskId != actor.TaskId
            || session.InvitationGeneration != actor.Generation
            || !string.Equals(session.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
        {
            return false;
        }

        if (session.State is WorkerSessionState.Revoked or WorkerSessionState.Invalidated or WorkerSessionState.Expired
            || (session.State == WorkerSessionState.Active && now >= session.ExpiresAt))
        {
            return false;
        }

        return task is not null
            && task.IsInvitationActive
            && task.ExecutionMethod == CareTaskExecutionMethod.Worker
            && task.Status is CareTaskStatus.Scheduled or CareTaskStatus.InProgress
            && state is not null
            && !state.IsClosed
            && state.InvitationGeneration == actor.Generation
            && string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal);
    }
}
