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

namespace HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;

internal sealed class UpdateCareTaskDetailsCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerSecurityRepository? workerSecurityRepository = null,
    IWorkerPortalCoordinator? workerPortalCoordinator = null)
    : IRequestHandler<UpdateCareTaskDetailsCommand, Result<UpdateCareTaskDetailsResponseDto>>
{
    public async Task<Result<UpdateCareTaskDetailsResponseDto>> Handle(
        UpdateCareTaskDetailsCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<UpdateCareTaskDetailsResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (workerSecurityRepository is not null && workerPortalCoordinator is not null)
        {
            return await workerPortalCoordinator.ExecuteAsync(
                [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.Id)],
                ct => ExecuteUpdateAsync(request, originalRowVersion, ct),
                cancellationToken);
        }

        return await ExecuteUpdateAsync(request, originalRowVersion, cancellationToken);
    }

    private async Task<Result<UpdateCareTaskDetailsResponseDto>> ExecuteUpdateAsync(
        UpdateCareTaskDetailsCommand request,
        byte[] originalRowVersion,
        CancellationToken cancellationToken)
    {

        var task = await careTaskRepository.GetWithDetailsByIdAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<UpdateCareTaskDetailsResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<UpdateCareTaskDetailsResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<UpdateCareTaskDetailsResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (task.Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure<UpdateCareTaskDetailsResponseDto>(CareTaskErrors.DetailsLockedAfterStart);
        }

        var now = timeProvider.GetUtcNow();
        var wasWorkerExecution = task.ExecutionMethod == CareTaskExecutionMethod.Worker;
        var updateDetailsResult = task.UpdateDetails(request.WorkInstructions, request.Notes, request.ExecutionMethod);
        if (updateDetailsResult.IsFailure)
        {
            return Result.Failure<UpdateCareTaskDetailsResponseDto>(updateDetailsResult.Error);
        }

        var allItemIds = task.Resources.Select(r => r.InventoryItemId)
            .Concat(request.PlannedResources?.Select(p => p.InventoryItemId) ?? [])
            .Distinct()
            .ToList();

        var loadedItems = allItemIds.Count > 0
            ? await inventoryItemRepository.GetByIdsAsync(allItemIds, cancellationToken)
            : [];
        var itemMap = loadedItems.ToDictionary(i => i.Id);

        if (request.PlannedResources is not null)
        {
            if (request.PlannedResources.Count == 0)
            {
                var existingResources = task.Resources.ToList();
                foreach (var res in existingResources)
                {
                    var item = res.InventoryItem ?? itemMap.GetValueOrDefault(res.InventoryItemId);
                    if (item is not null)
                    {
                        var remResult = task.RemovePlannedResource(item, now);
                        if (remResult.IsFailure)
                        {
                            return Result.Failure<UpdateCareTaskDetailsResponseDto>(remResult.Error);
                        }
                    }
                }
            }
            else
            {
                var requestedItemIds = request.PlannedResources.Select(p => p.InventoryItemId).ToHashSet();
                var resourcesToRemove = task.Resources.Where(r => !requestedItemIds.Contains(r.InventoryItemId)).ToList();
                foreach (var res in resourcesToRemove)
                {
                    var item = res.InventoryItem ?? itemMap.GetValueOrDefault(res.InventoryItemId);
                    if (item is not null)
                    {
                        var remResult = task.RemovePlannedResource(item, now);
                        if (remResult.IsFailure)
                        {
                            return Result.Failure<UpdateCareTaskDetailsResponseDto>(remResult.Error);
                        }
                    }
                }

                foreach (var input in request.PlannedResources)
                {
                    var existing = task.Resources.FirstOrDefault(r => r.InventoryItemId == input.InventoryItemId);
                    if (existing is not null)
                    {
                        var item = existing.InventoryItem ?? itemMap.GetValueOrDefault(existing.InventoryItemId);
                        if (item is null)
                        {
                            return Result.Failure<UpdateCareTaskDetailsResponseDto>(InventoryItemErrors.NotFound(existing.InventoryItemId));
                        }

                        var updResult = task.UpdatePlannedResourceQuantity(item, input.PlannedQuantity, now);
                        if (updResult.IsFailure)
                        {
                            return Result.Failure<UpdateCareTaskDetailsResponseDto>(updResult.Error);
                        }
                    }
                    else
                    {
                        if (!itemMap.TryGetValue(input.InventoryItemId, out var item) || item.MemberOrchardId != task.MemberOrchardId)
                        {
                            return Result.Failure<UpdateCareTaskDetailsResponseDto>(InventoryItemErrors.NotFound(input.InventoryItemId));
                        }

                        var addResult = task.AddPlannedResource(item, input.PlannedQuantity, now);
                        if (addResult.IsFailure)
                        {
                            return Result.Failure<UpdateCareTaskDetailsResponseDto>(addResult.Error);
                        }
                    }
                }
            }
        }

        var warnings = new List<TaskResourceShortageWarningDto>();
        foreach (var r in task.Resources)
        {
            var item = r.InventoryItem ?? itemMap.GetValueOrDefault(r.InventoryItemId);
            if (item is not null)
            {
                decimal shortage = item.ItemType == InventoryItemType.ReusableTool
                    ? r.PlannedQuantity - r.ReservedQuantity
                    : Math.Max(0m, -item.MaterialAvailableQuantity);

                if (shortage > 0m)
                {
                    warnings.Add(new TaskResourceShortageWarningDto
                    {
                        InventoryItemId = r.InventoryItemId,
                        ShortageQuantity = shortage
                    });
                }
            }
        }

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "WorkInstructions,Notes,ExecutionMethod,Resources",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new { ExecutionMethod = task.ExecutionMethod.ToString() }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        if (workerSecurityRepository is not null
            && wasWorkerExecution
            && request.ExecutionMethod == CareTaskExecutionMethod.Personal)
        {
            task.DeactivateInvitation();
            var taskSecurityState = await workerSecurityRepository.GetTaskSecurityStateAsync(task.Id, cancellationToken);
            if (taskSecurityState is not null)
            {
                taskSecurityState.CloseGeneration(now);
                await workerSecurityRepository.InvalidateGenerationCredentialsAsync(
                    task.Id,
                    taskSecurityState.InvitationGeneration,
                    now,
                    "SwitchedToPersonal",
                    cancellationToken);
            }
        }

        return Result.Success(new UpdateCareTaskDetailsResponseDto(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            ShortageWarnings = warnings
        });
    }
}
