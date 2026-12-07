using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;

internal sealed class CancelCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerSecurityRepository? workerSecurityRepository = null,
    IWorkerPortalCoordinator? workerPortalCoordinator = null)
    : IRequestHandler<CancelCareTaskCommand, Result<CancelCareTaskResponseDto>>
{
    public async Task<Result<CancelCareTaskResponseDto>> Handle(
        CancelCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<CancelCareTaskResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (workerSecurityRepository is not null && workerPortalCoordinator is not null)
        {
            var coordinatedResult = await workerPortalCoordinator.ExecuteAsync(
                [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.Id)],
                ct => ExecuteCancelAsync(request, originalRowVersion, ct),
                cancellationToken);
            if (coordinatedResult.IsFailure &&
                (coordinatedResult.Error.Code == WorkerPortalErrors.CommitAmbiguous.Code ||
                 coordinatedResult.Error.Code == WorkerPortalErrors.CoordinationUnavailable.Code))
            {
                throw new InvalidOperationException(coordinatedResult.Error.Description);
            }

            return coordinatedResult;
        }

        return await ExecuteCancelAsync(request, originalRowVersion, cancellationToken);
    }

    private async Task<Result<CancelCareTaskResponseDto>> ExecuteCancelAsync(
        CancelCareTaskCommand request,
        byte[] originalRowVersion,
        CancellationToken cancellationToken)
    {

        var task = await careTaskRepository.GetForCancellationAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<CancelCareTaskResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CancelCareTaskResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<CancelCareTaskResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var now = timeProvider.GetUtcNow();
        var reservedItemIds = task.Resources
            .Where(r => r.ReservedQuantity > 0m)
            .Select(r => r.InventoryItemId)
            .Distinct()
            .ToList();

        var itemsToRelease = new List<InventoryItem>();
        if (reservedItemIds.Count > 0)
        {
            var loadedItems = await inventoryItemRepository.GetByIdsAsync(reservedItemIds, cancellationToken);
            var itemMap = loadedItems.ToDictionary(i => i.Id);
            foreach (var r in task.Resources.Where(r => r.ReservedQuantity > 0m))
            {
                var item = r.InventoryItem ?? itemMap.GetValueOrDefault(r.InventoryItemId);
                if (item is not null && !itemsToRelease.Contains(item))
                {
                    itemsToRelease.Add(item);
                }
            }
        }

        var cancelResult = task.Cancel(request.CancellationReason, now, itemsToRelease);
        if (cancelResult.IsFailure)
        {
            return Result.Failure<CancelCareTaskResponseDto>(cancelResult.Error);
        }

        // Cancelling a care task never discharges its obligation.
        if (task.ExpectedCare is { } expectedCare
            && (task.ExpectedCareOccurrenceNumber is null || task.ExpectedCareOccurrenceNumber == expectedCare.OccurrenceNumber))
        {
            var hasOtherTasks = await careTaskRepository.HasOtherNonCancelledTasksForExpectedCareOccurrenceAsync(
                expectedCare.Id, expectedCare.OccurrenceNumber, task.Id, cancellationToken);
            if (!hasOtherTasks)
            {
                expectedCare.RevertToPlanned();
            }
        }

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "Status,CancellationReason",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new { Status = task.Status.ToString(), CancellationReason = task.CancellationReason }),
            reason: request.CancellationReason,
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
                    "TaskCancelled",
                    cancellationToken);
            }
        }

        return Result.Success(new CancelCareTaskResponseDto(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Status = task.Status,
            CancellationReason = task.CancellationReason!
        });
    }
}
