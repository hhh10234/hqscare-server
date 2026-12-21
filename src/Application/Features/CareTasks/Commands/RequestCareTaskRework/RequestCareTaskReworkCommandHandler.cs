using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Commands.RequestCareTaskRework;

internal sealed class RequestCareTaskReworkCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerSecurityRepository? workerSecurityRepository = null,
    IWorkerPortalCoordinator? workerPortalCoordinator = null,
    IWorkerReworkProjection? reworkProjection = null)
    : IRequestHandler<RequestCareTaskReworkCommand, Result<CareTaskActionResponse>>
{
    public async Task<Result<CareTaskActionResponse>> Handle(
        RequestCareTaskReworkCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<CareTaskActionResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (workerSecurityRepository is not null
            && workerPortalCoordinator is not null
            && await workerSecurityRepository.GetTaskSecurityStateAsync(request.Id, cancellationToken) is not null)
        {
            return await workerPortalCoordinator.ExecuteAsync(
                [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.Id)],
                ct => ExecuteReworkAsync(request, originalRowVersion, ct),
                cancellationToken);
        }

        return await ExecuteReworkAsync(request, originalRowVersion, cancellationToken);
    }

    private async Task<Result<CareTaskActionResponse>> ExecuteReworkAsync(
        RequestCareTaskReworkCommand request,
        byte[] originalRowVersion,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetWithDetailsByIdAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || !orchard.OwnerId.HasValue || orchard.OwnerId.Value != currentUser.Id)
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.NotFound(request.Id));
        }

        var orchardOwnerId = orchard.OwnerId.Value;

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<CareTaskActionResponse>(CommonErrors.ConcurrencyConflict);
        }

        var now = timeProvider.GetUtcNow();
        var reworkResult = task.RequestRework(currentUser.Id, orchardOwnerId, request.ReworkReason, now);
        if (reworkResult.IsFailure)
        {
            return Result.Failure<CareTaskActionResponse>(reworkResult.Error);
        }

        // Publish the history-only projection before committing the status change.
        // The coordinator rolls back the task and the projection together on failure.
        if (task.ExecutionMethod == CareTaskExecutionMethod.Worker)
        {
            if (reworkProjection is null)
            {
                return Result.Failure<CareTaskActionResponse>(WorkerPortalErrors.ProjectionUnavailable);
            }

            var published = await reworkProjection.PublishReworkAsync(task, now, cancellationToken);
            if (published.IsFailure)
            {
                return Result.Failure<CareTaskActionResponse>(published.Error);
            }
        }

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "Status,CurrentCompletion,CompletionHistory,ReworkReason",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                Status = task.Status.ToString(),
                ReworkReason = task.ReworkReason
            }),
            reason: request.ReworkReason.Trim(),
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        if (workerSecurityRepository is not null)
        {
            var taskSecurityState = await workerSecurityRepository.GetTaskSecurityStateAsync(task.Id, cancellationToken);
            if (taskSecurityState is not null)
            {
                taskSecurityState.CloseGeneration(now);
                await workerSecurityRepository.InvalidateGenerationCredentialsAsync(
                    task.Id,
                    taskSecurityState.InvitationGeneration,
                    now,
                    "ReworkRequested",
                    cancellationToken);
            }
        }

        return Result.Success(new CareTaskActionResponse(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Status = task.Status.ToString(),
            StartedAt = task.StartedAt,
            CompletedAt = task.CurrentCompletion?.CompletedAt,
            VerifiedAt = task.VerifiedAt,
            NextExpectedDate = task.NextExpectedDate
        });
    }
}
