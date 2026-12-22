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

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateRejoinRequest;

internal sealed class CreateRejoinRequestCommandHandler(
    ICareTaskRepository careTaskRepository,
    IWorkerSecurityRepository securityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerTokenIssuer tokenIssuer,
    IWorkerPortalCoordinator coordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<CreateRejoinRequestCommand, Result<WorkerRecoveryReceiptResponse>>
{
    public async Task<Result<WorkerRecoveryReceiptResponse>> Handle(
        CreateRejoinRequestCommand request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerJoinActorContext joinActor)
        {
            return Result.Failure<WorkerRecoveryReceiptResponse>(WorkerPortalErrors.CredentialRejected);
        }

        var utcNow = timeProvider.GetUtcNow();
        var preSession = await securityRepository.GetSessionByIdAsync(joinActor.SessionId, cancellationToken);
        var preRoot = await securityRepository.GetSecurityRootAsync(cancellationToken);
        var preState = await securityRepository.GetTaskSecurityStateAsync(joinActor.TaskId, cancellationToken);
        var preTask = await careTaskRepository.GetByIdAsync(joinActor.TaskId, cancellationToken);

        if (!WorkerInvitationCredentialPolicy.IsBootstrapCredentialValid(preSession, preTask, preState, preRoot, joinActor, utcNow))
        {
            return Result.Failure<WorkerRecoveryReceiptResponse>(WorkerPortalErrors.CredentialRejected);
        }

        if (request.TaskId != joinActor.TaskId)
        {
            return Result.Failure<WorkerRecoveryReceiptResponse>(CareTaskErrors.NotFound(request.TaskId));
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
                return Result.Failure<WorkerRecoveryReceiptResponse>(rl.Error);
            }
        }

        var trimmedName = request.Name.Trim();
        var trimmedPhone = request.PhoneNumber.Trim();

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, joinActor.TaskId)],
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var bootstrapSession = await securityRepository.GetSessionByIdAsync(joinActor.SessionId, ct);
                var root = await securityRepository.GetSecurityRootAsync(ct);
                var state = await securityRepository.GetTaskSecurityStateAsync(joinActor.TaskId, ct);
                var task = await careTaskRepository.GetWithDetailsByIdAsync(joinActor.TaskId, ct);

                if (!WorkerInvitationCredentialPolicy.IsBootstrapCredentialValid(bootstrapSession, task, state, root, joinActor, now))
                {
                    return Result.Failure<WorkerRecoveryReceiptResponse>(WorkerPortalErrors.CredentialRejected);
                }

                if (bootstrapSession!.AttemptMode is not null)
                {
                    if (bootstrapSession.AttemptMode != WorkerAttemptMode.ExplicitRejoin
                        || !string.Equals(bootstrapSession.CanonicalName, trimmedName, StringComparison.Ordinal)
                        || !string.Equals(bootstrapSession.CanonicalPhoneNumber, trimmedPhone, StringComparison.Ordinal))
                    {
                        return Result.Failure<WorkerRecoveryReceiptResponse>(WorkerPortalErrors.JoinIntentMismatch);
                    }

                    if (bootstrapSession.OutcomeKind == WorkerOutcomeKind.RecoveryPending
                        && bootstrapSession.OutcomeTargetId.HasValue)
                    {
                        var existingReq = await securityRepository.GetRejoinRequestByIdAsync(
                            task!.Id,
                            bootstrapSession.OutcomeTargetId.Value,
                            ct);
                        if (existingReq is null
                            || existingReq.State is WorkerRejoinRequestState.Invalidated or WorkerRejoinRequestState.Expired
                            || now >= existingReq.ExpiresAt)
                        {
                            return Result.Failure<WorkerRecoveryReceiptResponse>(WorkerPortalErrors.CredentialRejected);
                        }

                        var recSessionId = existingReq.RecoverySessionId ?? existingReq.Id;
                        var materialized = tokenIssuer.MaterializeWorkerRecoveryToken(
                            recSessionId,
                            existingReq.Id,
                            task.Id,
                            state!.InvitationGeneration,
                            root.RestoreEpoch,
                            existingReq.IssuedRecoveryKid,
                            existingReq.RecoveryJti,
                            existingReq.CreatedAt,
                            existingReq.ExpiresAt);

                        return Result.Success(new WorkerRecoveryReceiptResponse(
                            existingReq.Id,
                            existingReq.State.ToString(),
                            materialized.AccessToken,
                            "Bearer",
                            existingReq.ExpiresAt,
                            $"/api/worker-portal/tasks/{task.Id}/rejoin-requests/{existingReq.Id}"));
                    }
                }

                if (!WorkerAssignmentPolicy.Allows(task!, trimmedPhone))
                {
                    return Result.Failure<WorkerRecoveryReceiptResponse>(WorkerPortalErrors.TaskAlreadyAssigned);
                }

                var activeReservation = await securityRepository.GetActiveReservationByBootstrapSidAsync(
                    task!.Id,
                    bootstrapSession.Id,
                    now,
                    ct);

                WorkerSeatClass seatClass;
                Guid? reservationId = null;
                if (activeReservation is not null)
                {
                    seatClass = WorkerSeatClass.OwnerReserved;
                    reservationId = activeReservation.Id;
                }
                else
                {
                    var activePublicCount = await securityRepository.CountActivePublicRecoveryOccupancyAsync(
                        task.Id,
                        state!.InvitationGeneration,
                        now,
                        ct);
                    if (activePublicCount >= 2)
                    {
                        return Result.Failure<WorkerRecoveryReceiptResponse>(new WorkerPortalRateLimitRejectedError(60));
                    }

                    seatClass = WorkerSeatClass.Public;
                }

                var rejoinRequestId = Guid.NewGuid();
                var recoverySessionId = Guid.NewGuid();
                var issuedRecovery = tokenIssuer.IssueWorkerRecoveryToken(
                    recoverySessionId,
                    rejoinRequestId,
                    task.Id,
                    state!.InvitationGeneration,
                    root.RestoreEpoch);

                if (activeReservation is not null)
                {
                    activeReservation.Consume(rejoinRequestId);
                }

                var rejoinRequest = WorkerRejoinRequest.Create(
                    rejoinRequestId,
                    task.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch,
                    bootstrapSession.Id,
                    seatClass,
                    reservationId,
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
                bootstrapSession.RecordAttemptIntent(WorkerAttemptMode.ExplicitRejoin, trimmedName, trimmedPhone);
                bootstrapSession.MarkConsumedRecovery(rejoinRequestId, now);

                var audit = ChangeHistory.Create(
                    entityType: "WorkerRejoinRequest",
                    entityId: rejoinRequestId,
                    action: "Create",
                    changedFields: "SeatClass,State",
                    oldValues: null,
                    newValues: JsonSerializer.Serialize(new { SeatClass = seatClass.ToString(), State = nameof(WorkerRejoinRequestState.Pending) }),
                    reason: null,
                    changedBy: null,
                    actorType: ActorType.WorkerToken,
                    changedAt: now,
                    clientIp: clientIpProvider.ClientIp);

                await changeHistoryRepository.AddAsync(audit, ct);

                return Result.Success(new WorkerRecoveryReceiptResponse(
                    rejoinRequestId,
                    nameof(WorkerRejoinRequestState.Pending),
                    issuedRecovery.AccessToken,
                    "Bearer",
                    issuedRecovery.ExpiresAt,
                    $"/api/worker-portal/tasks/{task.Id}/rejoin-requests/{rejoinRequestId}"));
            },
            cancellationToken);
    }
}
