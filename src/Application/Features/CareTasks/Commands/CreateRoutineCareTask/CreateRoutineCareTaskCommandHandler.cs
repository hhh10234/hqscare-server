using System.Globalization;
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

namespace HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;

internal sealed class CreateRoutineCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    ICropSeasonRepository cropSeasonRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantRepository plantRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IStageLockTransactionManager stageLockTransactionManager)
    : IRequestHandler<CreateRoutineCareTaskCommand, Result<CreateCareTaskResponseDto>>
{
    public async Task<Result<CreateCareTaskResponseDto>> Handle(
        CreateRoutineCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        var initialSeason = await cropSeasonRepository.GetWithPlanAndStagesByIdAsync(request.CropSeasonId, cancellationToken);
        if (initialSeason is null || initialSeason.Zone is null)
        {
            return Result.Failure<CreateCareTaskResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var memberOrchard = await memberOrchardRepository.GetByIdAsync(initialSeason.Zone.MemberOrchardId, cancellationToken);
        if (memberOrchard is null || memberOrchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CreateCareTaskResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var stageLock = await stageLockTransactionManager.BeginStageLockAsync(request.CropSeasonStageId, cancellationToken);
        try
        {
            var result = await ExecuteLockedAsync(request, memberOrchard, cancellationToken);
            if (result.IsFailure)
            {
                await stageLock.RollbackAsync(CancellationToken.None);
                await stageLock.DisposeAsync();
            }

            return result;
        }
        catch
        {
            await stageLock.RollbackAsync(CancellationToken.None);
            await stageLock.DisposeAsync();
            throw;
        }
    }

    private async Task<Result<CreateCareTaskResponseDto>> ExecuteLockedAsync(
        CreateRoutineCareTaskCommand request,
        MemberOrchard memberOrchard,
        CancellationToken cancellationToken)
    {
        var season = await cropSeasonRepository.GetWithPlanAndStagesByIdAsync(request.CropSeasonId, cancellationToken);
        if (season is null || season.Zone is null)
        {
            return Result.Failure<CreateCareTaskResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (season.Status != CropSeasonStatus.Active)
        {
            return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CropSeasonNotActive);
        }

        var stage = season.Stages.FirstOrDefault(s => s.Id == request.CropSeasonStageId);
        if (stage is null)
        {
            return Result.Failure<CreateCareTaskResponseDto>(CropSeasonErrors.StageNotFound);
        }

        if (stage.Status != CropSeasonStageStatus.Active)
        {
            return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CrossOrchardTarget);
        }

        ExpectedCare? expectedCare = null;
        if (request.ExpectedCareId.HasValue)
        {
            expectedCare = stage.ExpectedCares.FirstOrDefault(ec => ec.Id == request.ExpectedCareId.Value);
            if (expectedCare is null)
            {
                var inOtherStage = season.Stages.SelectMany(s => s.ExpectedCares).Any(ec => ec.Id == request.ExpectedCareId.Value);
                if (inOtherStage)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CrossOrchardTarget);
                }

                return Result.Failure<CreateCareTaskResponseDto>(CropSeasonErrors.CareActionNotFound);
            }
        }

        Zone? targetZone = null;
        PlantingRow? targetRow = null;
        Plant? targetPlant = null;
        List<Plant>? specificPlants = null;

        switch (request.TargetScope)
        {
            case CareTaskTargetScope.Zone:
                if (!request.TargetZoneId.HasValue)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CrossOrchardTarget);
                }

                targetZone = await zoneRepository.GetByIdAsync(request.TargetZoneId.Value, cancellationToken);
                if (targetZone is null || targetZone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(ZoneErrors.NotFound(request.TargetZoneId.Value));
                }

                break;

            case CareTaskTargetScope.Row:
                if (!request.TargetRowId.HasValue)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CrossOrchardTarget);
                }

                targetRow = await plantingRowRepository.GetByIdAsync(request.TargetRowId.Value, cancellationToken);
                if (targetRow is null)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(PlantingRowErrors.NotFound(request.TargetRowId.Value));
                }

                targetZone = await zoneRepository.GetByIdAsync(targetRow.ZoneId, cancellationToken);
                if (targetZone is null || targetZone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(PlantingRowErrors.NotFound(request.TargetRowId.Value));
                }

                break;

            case CareTaskTargetScope.Plant:
                if (!request.TargetPlantId.HasValue)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CrossOrchardTarget);
                }

                var plants = await plantRepository.GetByIdsWithHierarchyAsync([request.TargetPlantId.Value], cancellationToken);
                targetPlant = plants.Count > 0 ? plants[0] : null;
                if (targetPlant is null ||
                    targetPlant.PlantPosition?.PlantingRow?.Zone is null ||
                    targetPlant.PlantPosition.PlantingRow.Zone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(PlantErrors.NotFound(request.TargetPlantId.Value));
                }

                break;

            case CareTaskTargetScope.SpecificPlants:
                if (!request.TargetZoneId.HasValue || request.SpecificPlantIds is null || request.SpecificPlantIds.Count == 0)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CrossOrchardTarget);
                }

                targetZone = await zoneRepository.GetByIdAsync(request.TargetZoneId.Value, cancellationToken);
                if (targetZone is null || targetZone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponseDto>(ZoneErrors.NotFound(request.TargetZoneId.Value));
                }

                var fetchedPlants = await plantRepository.GetByIdsWithHierarchyAsync(request.SpecificPlantIds, cancellationToken);
                var plantMap = fetchedPlants.ToDictionary(p => p.Id);
                specificPlants = new List<Plant>(request.SpecificPlantIds.Count);
                foreach (var plantId in request.SpecificPlantIds)
                {
                    if (!plantMap.TryGetValue(plantId, out var p) ||
                        p.PlantPosition?.PlantingRow?.Zone is null ||
                        p.PlantPosition.PlantingRow.Zone.MemberOrchardId != memberOrchard.Id)
                    {
                        return Result.Failure<CreateCareTaskResponseDto>(PlantErrors.NotFound(plantId));
                    }

                    specificPlants.Add(p);
                }

                break;

            default:
                return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.CrossOrchardTarget);
        }

        var now = timeProvider.GetUtcNow();
        int? cycleIntervalDays = null;
        CareAction? careAction = null;
        if (expectedCare is not null)
        {
            careAction = season.BaselineLifecycle?.Stages
                .SelectMany(ls => ls.SeasonalStages)
                .SelectMany(ss => ss.CareActions)
                .FirstOrDefault(ca => ca.Id == expectedCare.CareActionId);

            if (careAction is not null && careAction.Recurrence == CareActionRecurrence.Recurring)
            {
                var todayInVietnam = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
                var adjustments = season.CarePlan?.Adjustments ?? (IReadOnlyCollection<CarePlanAdjustment>)[];
                var candidates = adjustments
                    .Where(a => a.CareActionId == careAction.Id
                             && a.EffectiveDate <= todayInVietnam
                             && a.NewCycleIntervalDays.HasValue)
                    .ToList();

                if (candidates.Any(c => c.NewCycleIntervalDays!.Value <= 0))
                {
                    return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.InvalidStructuralAdjustmentInterval);
                }

                if (candidates.Count > 0)
                {
                    var maxEffectiveDate = candidates.Max(c => c.EffectiveDate);
                    var winningCandidates = candidates.Where(c => c.EffectiveDate == maxEffectiveDate).ToList();

                    if (winningCandidates.Count >= 2)
                    {
                        return Result.Failure<CreateCareTaskResponseDto>(CareTaskErrors.AmbiguousCarePlanAdjustment);
                    }

                    cycleIntervalDays = winningCandidates[0].NewCycleIntervalDays!.Value;
                }
                else
                {
                    cycleIntervalDays = careAction.CycleIntervalDays;
                }
            }
        }

        var createResult = CareTask.CreateRoutine(
            memberOrchard.Id,
            season.Id,
            stage.Id,
            request.TargetScope,
            request.ExecutionDate,
            request.ExecutionMethod,
            cropSeason: season,
            cropSeasonStage: stage,
            expectedCareId: request.ExpectedCareId,
            expectedCare: expectedCare,
            targetZoneId: request.TargetZoneId,
            targetZone: targetZone,
            targetRowId: request.TargetRowId,
            targetRow: targetRow,
            targetRowZone: targetZone,
            targetPlantId: request.TargetPlantId,
            targetPlant: targetPlant,
            specificPlants: specificPlants,
            workInstructions: request.WorkInstructions,
            notes: request.Notes,
            cycleIntervalDays: cycleIntervalDays);

        if (createResult.IsFailure)
        {
            return Result.Failure<CreateCareTaskResponseDto>(createResult.Error);
        }

        var task = createResult.Value;
        var warnings = new List<TaskResourceShortageWarningDto>();

        if (request.ExpectedCareId.HasValue)
        {
            if (request.PlannedResources is not null)
            {
                if (request.PlannedResources.Count > 0)
                {
                    var itemIds = request.PlannedResources.Select(r => r.InventoryItemId).Distinct().ToList();
                    var items = await inventoryItemRepository.GetByIdsAsync(itemIds, cancellationToken);
                    var itemMap = items.ToDictionary(i => i.Id);

                    foreach (var resInput in request.PlannedResources)
                    {
                        if (!itemMap.TryGetValue(resInput.InventoryItemId, out var item) || item.MemberOrchardId != memberOrchard.Id)
                        {
                            return Result.Failure<CreateCareTaskResponseDto>(InventoryItemErrors.NotFound(resInput.InventoryItemId));
                        }

                        var addResult = task.AddPlannedResource(item, resInput.PlannedQuantity, now);
                        if (addResult.IsFailure)
                        {
                            return Result.Failure<CreateCareTaskResponseDto>(addResult.Error);
                        }

                        if (addResult.Value.ShortageWarning is not null)
                        {
                            warnings.Add(new TaskResourceShortageWarningDto
                            {
                                InventoryItemId = addResult.Value.ShortageWarning.InventoryItemId,
                                ShortageQuantity = addResult.Value.ShortageWarning.ShortageQuantity
                            });
                        }
                    }
                }
            }
            else
            {
                if (careAction?.DefaultInventoryItemId.HasValue == true &&
                    careAction.DefaultQuantity.HasValue &&
                    careAction.DefaultQuantity.Value > 0m)
                {
                    var defaultItem = await inventoryItemRepository.GetByIdAsync(careAction.DefaultInventoryItemId.Value, cancellationToken);
                    if (defaultItem is null || defaultItem.MemberOrchardId != memberOrchard.Id)
                    {
                        return Result.Failure<CreateCareTaskResponseDto>(InventoryItemErrors.NotFound(careAction.DefaultInventoryItemId.Value));
                    }

                    var addResult = task.AddPlannedResource(defaultItem, careAction.DefaultQuantity.Value, now);
                    if (addResult.IsFailure)
                    {
                        return Result.Failure<CreateCareTaskResponseDto>(addResult.Error);
                    }

                    if (addResult.Value.ShortageWarning is not null)
                    {
                        warnings.Add(new TaskResourceShortageWarningDto
                        {
                            InventoryItemId = addResult.Value.ShortageWarning.InventoryItemId,
                            ShortageQuantity = addResult.Value.ShortageWarning.ShortageQuantity
                        });
                    }
                }
            }
        }
        else
        {
            if (request.PlannedResources is { Count: > 0 })
            {
                var itemIds = request.PlannedResources.Select(r => r.InventoryItemId).Distinct().ToList();
                var items = await inventoryItemRepository.GetByIdsAsync(itemIds, cancellationToken);
                var itemMap = items.ToDictionary(i => i.Id);

                foreach (var resInput in request.PlannedResources)
                {
                    if (!itemMap.TryGetValue(resInput.InventoryItemId, out var item) || item.MemberOrchardId != memberOrchard.Id)
                    {
                        return Result.Failure<CreateCareTaskResponseDto>(InventoryItemErrors.NotFound(resInput.InventoryItemId));
                    }

                    var addResult = task.AddPlannedResource(item, resInput.PlannedQuantity, now);
                    if (addResult.IsFailure)
                    {
                        return Result.Failure<CreateCareTaskResponseDto>(addResult.Error);
                    }

                    if (addResult.Value.ShortageWarning is not null)
                    {
                        warnings.Add(new TaskResourceShortageWarningDto
                        {
                            InventoryItemId = addResult.Value.ShortageWarning.InventoryItemId,
                            ShortageQuantity = addResult.Value.ShortageWarning.ShortageQuantity
                        });
                    }
                }
            }
        }

        await careTaskRepository.AddAsync(task, cancellationToken);

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Create",
            changedFields: "TaskType,TargetScope,Status,ExecutionDate",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new { Status = task.Status.ToString(), ExecutionDate = task.ExecutionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CreateCareTaskResponseDto(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Status = task.Status,
            ShortageWarnings = warnings
        });
    }
}
