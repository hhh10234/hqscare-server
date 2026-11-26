using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Commands.DenyWorkerRejoinRequest;

internal sealed class DenyWorkerRejoinRequestCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IWorkerSecurityRepository securityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerPortalCoordinator coordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<DenyWorkerRejoinRequestCommand, Result<WorkerRejoinDecisionResponseDto>>
{
    public async Task<Result<WorkerRejoinDecisionResponseDto>> Handle(
        DenyWorkerRejoinRequestCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RequestRowVersion, out var expectedRequestRowVersion)
            || !RowVersionHelper.TryParse(request.TaskRowVersion, out var expectedTaskRowVersion))
        {
            return Result.Failure<WorkerRejoinDecisionResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var preTask = await careTaskRepository.GetByIdAsync(request.TaskId, cancellationToken);
        if (preTask is null)
        {
            return Result.Failure<WorkerRejoinDecisionResponseDto>(CareTaskErrors.NotFound(request.TaskId));
        }

        var preOrchard = await memberOrchardRepository.GetByIdAsync(preTask.MemberOrchardId, cancellationToken);
        if (preOrchard is null || preOrchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<WorkerRejoinDecisionResponseDto>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (rateLimiter is not null)
        {
            var rl = await rateLimiter.CheckAndConsumeOwnerRejoinMutationAsync(currentUser.Id, preTask.Id, cancellationToken);
            if (rl.IsFailure)
            {
                return Result.Failure<WorkerRejoinDecisionResponseDto>(rl.Error);
            }
        }

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId)],
            async ct =>
            {
                var task = await careTaskRepository.GetByIdAsync(request.TaskId, ct);
                if (task is null)
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(CareTaskErrors.NotFound(request.TaskId));
                }

                var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, ct);
                if (orchard is null || orchard.OwnerId != currentUser.Id)
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(CareTaskErrors.NotFound(request.TaskId));
                }

                if (!task.RowVersion.SequenceEqual(expectedTaskRowVersion))
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(CommonErrors.ConcurrencyConflict);
                }

                if (!task.IsInvitationActive
                    || task.ExecutionMethod != CareTaskExecutionMethod.Worker
                    || task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(CareTaskErrors.InvalidStatusTransition);
                }

                var utcNow = timeProvider.GetUtcNow();
                var root = await securityRepository.GetSecurityRootAsync(ct);
                var state = await securityRepository.GetTaskSecurityStateAsync(task.Id, ct);
                if (state is null || state.IsClosed || !string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(CareTaskErrors.InvalidStatusTransition);
                }

                var rejoinRequest = await securityRepository.GetRejoinRequestForUpdateAsync(
                    task.Id,
                    request.RequestId,
                    expectedRequestRowVersion,
                    ct);
                if (rejoinRequest is null)
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(WorkerPortalErrors.RequestNotFound);
                }

                if (!rejoinRequest.RowVersion.SequenceEqual(expectedRequestRowVersion))
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(CommonErrors.ConcurrencyConflict);
                }

                if (rejoinRequest.InvitationGeneration != state.InvitationGeneration
                    || !string.Equals(rejoinRequest.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal)
                    || rejoinRequest.State != WorkerRejoinRequestState.Pending)
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(WorkerPortalErrors.RequestNotPending);
                }

                if (utcNow >= rejoinRequest.ExpiresAt)
                {
                    return Result.Failure<WorkerRejoinDecisionResponseDto>(WorkerPortalErrors.RequestExpired);
                }

                rejoinRequest.Deny(currentUser.Id, utcNow);

                var history = ChangeHistory.Create(
                    entityType: "WorkerRejoinRequest",
                    entityId: rejoinRequest.Id,
                    action: "Update",
                    changedFields: "State",
                    oldValues: JsonSerializer.Serialize(new { State = nameof(WorkerRejoinRequestState.Pending) }),
                    newValues: JsonSerializer.Serialize(new { State = nameof(WorkerRejoinRequestState.Denied) }),
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: utcNow,
                    clientIp: clientIpProvider.ClientIp);

                await changeHistoryRepository.AddAsync(history, ct);

                return Result.Success(new WorkerRejoinDecisionResponseDto(
                    rejoinRequest.Id,
                    nameof(WorkerRejoinRequestState.Denied),
                    () => RowVersionHelper.ToBase64(rejoinRequest.RowVersion),
                    () => RowVersionHelper.ToBase64(task.RowVersion)));
            },
            cancellationToken);
    }
}
