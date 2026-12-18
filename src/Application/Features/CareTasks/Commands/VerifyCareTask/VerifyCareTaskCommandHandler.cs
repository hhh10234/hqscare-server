using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.CareTasks.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.VerifyCareTask;

internal sealed class VerifyCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerSecurityRepository? workerSecurityRepository = null,
    IWorkerPortalCoordinator? workerPortalCoordinator = null,
    PendingCareTaskMaterializer? pendingCareTaskMaterializer = null)
    : IRequestHandler<VerifyCareTaskCommand, Result<CareTaskActionResponse>>
{
    public async Task<Result<CareTaskActionResponse>> Handle(
        VerifyCareTaskCommand request,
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
                ct => ExecuteVerifyAsync(request, originalRowVersion, ct),
                cancellationToken);
        }

        return await ExecuteVerifyAsync(request, originalRowVersion, cancellationToken);
    }

    private async Task<Result<CareTaskActionResponse>> ExecuteVerifyAsync(
        VerifyCareTaskCommand request,
        byte[] originalRowVersion,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetForVerificationAsync(request.Id, cancellationToken);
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

        List<TaskResourceVerificationInput>? domainInputs = null;
        if (request.ResourceVerifications is not null)
        {
            var requestedItemIds = request.ResourceVerifications.Select(v => v.InventoryItemId).Distinct().ToList();
            var localItems = task.Resources
                .Where(r => r.InventoryItem is not null)
                .Select(r => r.InventoryItem!)
                .ToDictionary(i => i.Id);

            var missingIds = requestedItemIds.Where(id => !localItems.ContainsKey(id)).ToList();
            if (missingIds.Count > 0)
            {
                var loadedItems = await inventoryItemRepository.GetByIdsAsync(missingIds, cancellationToken);
                foreach (var item in loadedItems)
                {
                    localItems[item.Id] = item;
                }
            }

            domainInputs = new List<TaskResourceVerificationInput>(request.ResourceVerifications.Count);
            foreach (var v in request.ResourceVerifications)
            {
                localItems.TryGetValue(v.InventoryItemId, out var item);
                domainInputs.Add(new TaskResourceVerificationInput(
                    v.InventoryItemId,
                    item!,
                    v.ActualQuantityUsed,
                    v.ReturnedQuantity,
                    v.DamagedQuantity,
                    v.LostQuantity));
            }
        }

        var oldStatus = task.Status.ToString();
        var oldVerifiedAt = task.VerifiedAt?.ToString("o", CultureInfo.InvariantCulture);
        var oldVerifiedByUserId = task.VerifiedByUserId;
        var oldTotalLaborCost = task.TotalLaborCost;
        var oldNextExpectedDate = task.NextExpectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var oldResources = task.Resources.Select(r => new
        {
            r.InventoryItemId,
            r.PlannedQuantity,
            r.ReservedQuantity,
            r.ActualQuantityUsed,
            r.ReturnedQuantity,
            r.DamagedQuantity,
            r.LostQuantity
        }).ToList();

        var now = timeProvider.GetUtcNow();
        var verifyResult = task.Verify(
            currentUser.Id,
            orchardOwnerId,
            now,
            domainInputs,
            request.ActualVerifiedDate,
            request.TotalLaborCost);

        if (verifyResult.IsFailure)
        {
            return Result.Failure<CareTaskActionResponse>(verifyResult.Error);
        }

        if (task.ExpectedCare is { } expectedCare
            && expectedCare.MarkVerified(task.Id, task.ExpectedCareOccurrenceNumber)
            && task.NextExpectedDate is { } nextDate
            && expectedCare.CareAction is { Recurrence: CareActionRecurrence.Recurring } careAction)
        {
            var completedOccurrenceNumber = expectedCare.OccurrenceNumber;
            expectedCare.AdvanceRecurringCycle(nextDate, careAction.AllowedToleranceDays);
            if (pendingCareTaskMaterializer is not null && task.CropSeasonId is { } seasonId
                && task.CropSeasonStage is { Status: CropSeasonStageStatus.Active } stage
                && (task.IsPlanGenerated || await careTaskRepository.HasPlanGeneratedTaskForOccurrenceAsync(
                    expectedCare.Id, completedOccurrenceNumber, includeCancelled: true, cancellationToken)))
            {
                var pending = await pendingCareTaskMaterializer.MaterializeAsync(task.MemberOrchardId, seasonId,
                    stage, [expectedCare], now, cancellationToken);
                if (pending.IsFailure)
                {
                    return Result.Failure<CareTaskActionResponse>(pending.Error);
                }
            }
        }

        var newResources = task.Resources.Select(r => new
        {
            r.InventoryItemId,
            r.PlannedQuantity,
            r.ReservedQuantity,
            r.ActualQuantityUsed,
            r.ReturnedQuantity,
            r.DamagedQuantity,
            r.LostQuantity
        }).ToList();

        var nextDateStr = task.NextExpectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var nextDateChanged = nextDateStr != oldNextExpectedDate;
        var changedFields = nextDateChanged
            ? "Status,VerifiedAt,VerifiedByUserId,TotalLaborCost,NextExpectedDate,Resources"
            : "Status,VerifiedAt,VerifiedByUserId,TotalLaborCost,Resources";

        object oldValuesObj = nextDateChanged
            ? new
            {
                Status = oldStatus,
                VerifiedAt = oldVerifiedAt,
                VerifiedByUserId = oldVerifiedByUserId,
                TotalLaborCost = oldTotalLaborCost,
                NextExpectedDate = oldNextExpectedDate,
                Resources = oldResources
            }
            : new
            {
                Status = oldStatus,
                VerifiedAt = oldVerifiedAt,
                VerifiedByUserId = oldVerifiedByUserId,
                TotalLaborCost = oldTotalLaborCost,
                Resources = oldResources
            };

        object newValuesObj = nextDateChanged
            ? new
            {
                Status = task.Status.ToString(),
                VerifiedAt = task.VerifiedAt?.ToString("o", CultureInfo.InvariantCulture),
                VerifiedByUserId = task.VerifiedByUserId,
                TotalLaborCost = task.TotalLaborCost,
                NextExpectedDate = nextDateStr,
                Resources = newResources
            }
            : new
            {
                Status = task.Status.ToString(),
                VerifiedAt = task.VerifiedAt?.ToString("o", CultureInfo.InvariantCulture),
                VerifiedByUserId = task.VerifiedByUserId,
                TotalLaborCost = task.TotalLaborCost,
                Resources = newResources
            };

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: changedFields,
            oldValues: JsonSerializer.Serialize(oldValuesObj),
            newValues: JsonSerializer.Serialize(newValuesObj),
            reason: null,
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
                    "TaskVerified",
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
