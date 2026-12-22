using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Commands.ApproveWorkerRejoinRequest;

internal sealed class ApproveWorkerRejoinRequestCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IWorkerRepository workerRepository,
    IWorkerSecurityRepository securityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerPortalCoordinator coordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<ApproveWorkerRejoinRequestCommand, Result<WorkerRejoinDecisionResponse>>
{
    public async Task<Result<WorkerRejoinDecisionResponse>> Handle(
        ApproveWorkerRejoinRequestCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RequestRowVersion, out var expectedRequestRowVersion)
            || !RowVersionHelper.TryParse(request.TaskRowVersion, out var expectedTaskRowVersion))
        {
            return Result.Failure<WorkerRejoinDecisionResponse>(CommonErrors.ConcurrencyConflict);
        }

        var guard = new WorkerRejoinDecisionGuard(careTaskRepository, memberOrchardRepository, securityRepository, currentUser, timeProvider);
        var preTask = await guard.FindOwnedTaskAsync(request.TaskId, cancellationToken);
        if (preTask is null)
        {
            return Result.Failure<WorkerRejoinDecisionResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (rateLimiter is not null)
        {
            var rl = await rateLimiter.CheckAndConsumeOwnerRejoinMutationAsync(currentUser.Id, preTask.Id, cancellationToken);
            if (rl.IsFailure)
            {
                return Result.Failure<WorkerRejoinDecisionResponse>(rl.Error);
            }
        }

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId)],
            async ct =>
            {
                var decision = await guard.ReadPendingInLockAsync(
                    request.TaskId, request.RequestId, expectedTaskRowVersion, expectedRequestRowVersion, ct);
                if (decision.IsFailure)
                {
                    return Result.Failure<WorkerRejoinDecisionResponse>(decision.Error);
                }

                var (task, rejoinRequest, utcNow) = decision.Value;

                var assignedTask = await careTaskRepository.GetWithDetailsByIdAsync(task.Id, ct);
                if (assignedTask is null)
                {
                    return Result.Failure<WorkerRejoinDecisionResponse>(CareTaskErrors.NotFound(task.Id));
                }

                if (!WorkerAssignmentPolicy.Allows(assignedTask, rejoinRequest.RequestedPhone, request.SelectedWorkerId))
                {
                    return Result.Failure<WorkerRejoinDecisionResponse>(WorkerPortalErrors.TaskAlreadyAssigned);
                }

                var worker = await workerRepository.GetByIdAsync(request.SelectedWorkerId, ct);
                if (worker is null || worker.MemberOrchardId != task.MemberOrchardId)
                {
                    return Result.Failure<WorkerRejoinDecisionResponse>(WorkerErrors.NotFound(request.SelectedWorkerId));
                }

                rejoinRequest.Approve(worker.Id, currentUser.Id, utcNow);

                var history = ChangeHistory.Create(
                    entityType: "WorkerRejoinRequest",
                    entityId: rejoinRequest.Id,
                    action: "Update",
                    changedFields: "State,SelectedWorkerId",
                    oldValues: JsonSerializer.Serialize(new { State = nameof(WorkerRejoinRequestState.Pending) }),
                    newValues: JsonSerializer.Serialize(new { State = nameof(WorkerRejoinRequestState.Approved), SelectedWorkerId = worker.Id }),
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: utcNow,
                    clientIp: clientIpProvider.ClientIp);

                await changeHistoryRepository.AddAsync(history, ct);

                return Result.Success(new WorkerRejoinDecisionResponse(
                    rejoinRequest.Id,
                    nameof(WorkerRejoinRequestState.Approved),
                    () => RowVersionHelper.ToBase64(rejoinRequest.RowVersion),
                    () => RowVersionHelper.ToBase64(task.RowVersion)));
            },
            cancellationToken);
    }
}
