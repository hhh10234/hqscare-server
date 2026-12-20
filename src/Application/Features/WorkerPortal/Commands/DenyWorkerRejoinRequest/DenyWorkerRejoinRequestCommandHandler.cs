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
    : IRequestHandler<DenyWorkerRejoinRequestCommand, Result<WorkerRejoinDecisionResponse>>
{
    public async Task<Result<WorkerRejoinDecisionResponse>> Handle(
        DenyWorkerRejoinRequestCommand request,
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

                return Result.Success(new WorkerRejoinDecisionResponse(
                    rejoinRequest.Id,
                    nameof(WorkerRejoinRequestState.Denied),
                    () => RowVersionHelper.ToBase64(rejoinRequest.RowVersion),
                    () => RowVersionHelper.ToBase64(task.RowVersion)));
            },
            cancellationToken);
    }
}
