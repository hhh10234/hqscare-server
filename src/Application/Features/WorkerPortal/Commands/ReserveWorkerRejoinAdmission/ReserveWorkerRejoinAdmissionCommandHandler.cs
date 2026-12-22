using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Commands.ReserveWorkerRejoinAdmission;

internal sealed class ReserveWorkerRejoinAdmissionCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IWorkerSecurityRepository securityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerPortalCoordinator coordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<ReserveWorkerRejoinAdmissionCommand, Result<WorkerRejoinAdmissionReservationResponse>>
{
    public async Task<Result<WorkerRejoinAdmissionReservationResponse>> Handle(
        ReserveWorkerRejoinAdmissionCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.TaskRowVersion, out var expectedTaskRowVersion))
        {
            return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CommonErrors.ConcurrencyConflict);
        }

        var preTask = await careTaskRepository.GetByIdAsync(request.TaskId, cancellationToken);
        if (preTask is null)
        {
            return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        var preOrchard = await memberOrchardRepository.GetByIdAsync(preTask.MemberOrchardId, cancellationToken);
        if (preOrchard is null || preOrchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (rateLimiter is not null)
        {
            var rl = await rateLimiter.CheckAndConsumeOwnerRejoinMutationAsync(currentUser.Id, preTask.Id, cancellationToken);
            if (rl.IsFailure)
            {
                return Result.Failure<WorkerRejoinAdmissionReservationResponse>(rl.Error);
            }
        }

        var receiptId = request.AdmissionReceiptId.Trim();

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId)],
            async ct =>
            {
                var task = await careTaskRepository.GetByIdAsync(request.TaskId, ct);
                if (task is null)
                {
                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CareTaskErrors.NotFound(request.TaskId));
                }

                var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, ct);
                if (orchard is null || orchard.OwnerId != currentUser.Id)
                {
                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CareTaskErrors.NotFound(request.TaskId));
                }

                if (!task.RowVersion.SequenceEqual(expectedTaskRowVersion))
                {
                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CommonErrors.ConcurrencyConflict);
                }

                if (!task.IsInvitationActive
                    || task.ExecutionMethod != CareTaskExecutionMethod.Worker
                    || task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
                {
                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CareTaskErrors.InvalidStatusTransition);
                }

                var utcNow = timeProvider.GetUtcNow();
                var root = await securityRepository.GetSecurityRootAsync(ct);
                var state = await securityRepository.GetTaskSecurityStateAsync(task.Id, ct);
                if (state is null || state.IsClosed || !string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
                {
                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(CareTaskErrors.InvalidStatusTransition);
                }

                var existingReservation = await securityRepository.GetReservationByReceiptAsync(task.Id, receiptId, ct);
                if (existingReservation is not null)
                {
                    if (existingReservation.State == WorkerReservationState.Reserved
                        && existingReservation.ExpiresAt > utcNow
                        && existingReservation.InvitationGeneration == state.InvitationGeneration
                        && string.Equals(existingReservation.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
                    {
                        return Result.Success(new WorkerRejoinAdmissionReservationResponse(
                            existingReservation.Id,
                            task.Id,
                            existingReservation.AdmissionReceiptId,
                            nameof(WorkerReservationState.Reserved),
                            existingReservation.ExpiresAt,
                            () => RowVersionHelper.ToBase64(task.RowVersion)));
                    }

                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(WorkerPortalErrors.AdmissionReceiptUnavailable);
                }

                var bootstrapSession = await securityRepository.GetSessionByAdmissionReceiptAsync(task.Id, receiptId, ct);
                if (bootstrapSession is null
                    || bootstrapSession.Purpose != WorkerPortalPurpose.WorkerJoin
                    || bootstrapSession.State != WorkerSessionState.Active
                    || bootstrapSession.AttemptMode is not null
                    || bootstrapSession.ExpiresAt <= utcNow
                    || bootstrapSession.InvitationGeneration != state.InvitationGeneration
                    || !string.Equals(bootstrapSession.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
                {
                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(WorkerPortalErrors.AdmissionReceiptUnavailable);
                }

                var seatBusy = await securityRepository.HasActiveReservedSeatOccupancyAsync(
                    task.Id,
                    state.InvitationGeneration,
                    utcNow,
                    ct);
                if (seatBusy)
                {
                    return Result.Failure<WorkerRejoinAdmissionReservationResponse>(WorkerPortalErrors.AdmissionSeatBusy);
                }

                var reservation = WorkerRejoinAdmissionReservation.Create(
                    Guid.NewGuid(),
                    task.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch,
                    bootstrapSession.Id,
                    receiptId,
                    currentUser.Id,
                    utcNow,
                    bootstrapSession.ExpiresAt);

                await securityRepository.AddReservationAsync(reservation, ct);

                var history = ChangeHistory.Create(
                    entityType: "WorkerRejoinAdmissionReservation",
                    entityId: reservation.Id,
                    action: "Create",
                    changedFields: "State,AdmissionReceiptId",
                    oldValues: null,
                    newValues: JsonSerializer.Serialize(new { State = nameof(WorkerReservationState.Reserved) }),
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: utcNow,
                    clientIp: clientIpProvider.ClientIp);

                await changeHistoryRepository.AddAsync(history, ct);

                return Result.Success(new WorkerRejoinAdmissionReservationResponse(
                    reservation.Id,
                    task.Id,
                    reservation.AdmissionReceiptId,
                    nameof(WorkerReservationState.Reserved),
                    reservation.ExpiresAt,
                    () => RowVersionHelper.ToBase64(task.RowVersion)));
            },
            cancellationToken);
    }
}
