using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.Services;

using HQSCare.Application.Features.CropSeasons.Common;

namespace HQSCare.Application.Features.CareTasks.Common;

internal sealed class RoutineCareTaskScheduling(
    ICareTaskRepository careTaskRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantRepository plantRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    PhiScheduleEvidence? phiEvidence,
    IPhiDecisionAudit? phiAudit)
{
    public async Task<Result<CreateCareTaskResponse>> ScheduleAsync(
        IRoutineCareTaskScheduleInput request,
        MemberOrchard memberOrchard,
        CropSeason season,
        CropSeasonStage stage,
        ExpectedCare? expectedCare,
        CareTask? pendingTask,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var today = now.ToVietnamDate();
        if ((pendingTask is not null || expectedCare is not null) && request.ExecutionDate < today)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.PastExecutionDateNotAllowed);
        }

        if (expectedCare is not null && !expectedCare.IsWithinDueWindow(request.ExecutionDate))
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.ExecutionDateOutsideDueWindow);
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
                    return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
                }

                targetZone = await zoneRepository.GetByIdAsync(request.TargetZoneId.Value, cancellationToken);
                if (targetZone is null || targetZone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponse>(ZoneErrors.NotFound(request.TargetZoneId.Value));
                }

                break;

            case CareTaskTargetScope.Row:
                if (!request.TargetRowId.HasValue)
                {
                    return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
                }

                targetRow = await plantingRowRepository.GetByIdAsync(request.TargetRowId.Value, cancellationToken);
                if (targetRow is null)
                {
                    return Result.Failure<CreateCareTaskResponse>(PlantingRowErrors.NotFound(request.TargetRowId.Value));
                }

                targetZone = await zoneRepository.GetByIdAsync(targetRow.ZoneId, cancellationToken);
                if (targetZone is null || targetZone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponse>(PlantingRowErrors.NotFound(request.TargetRowId.Value));
                }

                break;

            case CareTaskTargetScope.Plant:
                if (!request.TargetPlantId.HasValue)
                {
                    return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
                }

                var plants = await plantRepository.GetByIdsWithHierarchyAsync([request.TargetPlantId.Value], cancellationToken);
                targetPlant = plants.Count > 0 ? plants[0] : null;
                if (targetPlant is null ||
                    targetPlant.PlantPosition?.PlantingRow?.Zone is null ||
                    targetPlant.PlantPosition.PlantingRow.Zone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponse>(PlantErrors.NotFound(request.TargetPlantId.Value));
                }

                break;

            case CareTaskTargetScope.SpecificPlants:
                if (!request.TargetZoneId.HasValue || request.SpecificPlantIds is null || request.SpecificPlantIds.Count == 0)
                {
                    return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
                }

                targetZone = await zoneRepository.GetByIdAsync(request.TargetZoneId.Value, cancellationToken);
                if (targetZone is null || targetZone.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponse>(ZoneErrors.NotFound(request.TargetZoneId.Value));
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
                        return Result.Failure<CreateCareTaskResponse>(PlantErrors.NotFound(plantId));
                    }

                    specificPlants.Add(p);
                }

                break;

            default:
                return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
        }

        var actualZoneId = targetZone?.Id ?? targetPlant?.PlantPosition?.PlantingRow?.ZoneId;
        if (actualZoneId != season.ZoneId ||
            specificPlants?.Any(plant => plant.PlantPosition!.PlantingRow!.ZoneId != season.ZoneId) == true)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
        }

        int? cycleIntervalDays = null;
        CareAction? careAction = null;
        if (expectedCare is not null)
        {
            careAction = ResolvePinnedAction(season, expectedCare);
            var governed = careAction is not null && PhiScheduleRules.RequiresReview(careAction);
            var adjustments = season.CarePlan?.Adjustments ?? (IReadOnlyCollection<CarePlanAdjustment>)[];
            var original = expectedCare.ExpectedDate;
            if (pendingTask is null)
            {
                var previous = await careTaskRepository.GetEarliestCancelledDateAsync(
                    expectedCare.Id, expectedCare.OccurrenceNumber, cancellationToken);
                if (previous is { } cancelledDate && cancelledDate < original)
                {
                    original = cancelledDate;
                }
            }

            var phiError = await AssessPhiAsync(season, stage.Id, expectedCare, careAction, original, request.ExecutionDate, cancellationToken);
            if (phiError != Error.None)
            {
                return Result.Failure<CreateCareTaskResponse>(phiError);
            }

            if (careAction is not null && careAction.Recurrence == CareActionRecurrence.Recurring)
            {
                var candidates = adjustments
                    .Where(a => a.CareActionId == careAction.Id
                             && (!governed || a.TargetCropSeasonStageId == stage.Id && a.Status == CarePlanAdjustmentStatus.Applied)
                             && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                                 || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                             && a.EffectiveDate <= today
                             && a.NewCycleIntervalDays.HasValue)
                    .ToList();

                if (candidates.Any(c => c.NewCycleIntervalDays!.Value <= 0))
                {
                    return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.InvalidStructuralAdjustmentInterval);
                }

                if (candidates.Count > 0)
                {
                    var maxEffectiveDate = candidates.Max(c => c.EffectiveDate);
                    var winningCandidates = candidates.Where(c => c.EffectiveDate == maxEffectiveDate).ToList();

                    if (winningCandidates.Count >= 2)
                    {
                        return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.AmbiguousCarePlanAdjustment);
                    }

                    cycleIntervalDays = winningCandidates[0].NewCycleIntervalDays!.Value;
                }
                else
                {
                    cycleIntervalDays = careAction.CycleIntervalDays;
                }
            }
        }

        CareTask task;
        if (pendingTask is null)
        {
            var createResult = CareTask.CreateRoutine(
                memberOrchard.Id,
                season.Id,
                stage.Id,
                request.TargetScope,
                request.ExecutionDate,
                request.ExecutionMethod,
                cropSeason: season,
                cropSeasonStage: stage,
                expectedCareId: expectedCare?.Id,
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
                return Result.Failure<CreateCareTaskResponse>(createResult.Error);
            }

            task = createResult.Value;
        }
        else
        {
            if (expectedCare is null)
            {
                return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.InvalidStatusTransition);
            }

            var arranged = pendingTask.Schedule(season, stage, expectedCare, request.ExecutionDate, today,
                request.TargetScope, request.ExecutionMethod, request.TargetZoneId, targetZone,
                request.TargetRowId, targetRow, request.TargetPlantId, targetPlant, specificPlants,
                request.WorkInstructions, request.Notes, cycleIntervalDays);
            if (arranged.IsFailure)
            {
                return Result.Failure<CreateCareTaskResponse>(arranged.Error);
            }

            task = pendingTask;
        }

        var warnings = new List<TaskResourceShortageWarningResponse>();
        if (request.PlannedResources is { Count: > 0 } resources)
        {
            var items = await inventoryItemRepository.GetByIdsAsync(
                resources.Select(resource => resource.InventoryItemId).Distinct().ToList(), cancellationToken);
            var itemMap = items.ToDictionary(item => item.Id);
            foreach (var resource in resources)
            {
                if (!itemMap.TryGetValue(resource.InventoryItemId, out var item) || item.MemberOrchardId != memberOrchard.Id)
                {
                    return Result.Failure<CreateCareTaskResponse>(InventoryItemErrors.NotFound(resource.InventoryItemId));
                }

                var reservation = ReserveResource(task, item, resource.PlannedQuantity, now, warnings);
                if (reservation.IsFailure)
                {
                    return Result.Failure<CreateCareTaskResponse>(reservation.Error);
                }
            }
        }
        else if (request.PlannedResources is null && careAction?.DefaultInputProductId is { } productId
            && careAction.DefaultQuantity is > 0m)
        {
            var defaultItem = await inventoryItemRepository.GetByOrchardAndProductAsync(memberOrchard.Id, productId, cancellationToken);
            if (defaultItem is not null)
            {
                var reservation = ReserveResource(task, defaultItem, careAction.DefaultQuantity.Value, now, warnings);
                if (reservation.IsFailure)
                {
                    return Result.Failure<CreateCareTaskResponse>(reservation.Error);
                }
            }
        }

        if (pendingTask is null)
        {
            await careTaskRepository.AddAsync(task, cancellationToken);
        }
        else
        {
            await careTaskRepository.AddNewScheduleDetailsAsync(task, cancellationToken);
        }

        expectedCare?.MarkTaskScheduled();

        var status = task.Status.ToString();
        var executionDate = request.ExecutionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var newValues = pendingTask is null
            ? JsonSerializer.Serialize(new { Status = status, ExecutionDate = executionDate })
            : JsonSerializer.Serialize(new
            {
                Status = status,
                ExecutionDate = executionDate,
                ExecutionMethod = request.ExecutionMethod.ToString(),
                TargetScope = request.TargetScope.ToString(),
                task.ExpectedCareId,
                task.ExpectedCareOccurrenceNumber
            });

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: pendingTask is null ? "Create" : "Update",
            changedFields: pendingTask is null
                ? "TaskType,TargetScope,Status,ExecutionDate"
                : "TaskType,TargetScope,Status,ExecutionDate,ExecutionMethod,ExpectedCareId,ExpectedCareOccurrenceNumber",
            oldValues: pendingTask is null ? null : JsonSerializer.Serialize(new { Status = nameof(CareTaskStatus.PendingScheduling) }),
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CreateCareTaskResponse(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Status = task.Status,
            ShortageWarnings = warnings
        });
    }

    internal static CareAction? ResolvePinnedAction(CropSeason season, ExpectedCare expectedCare)
    {
        var linkedAction = expectedCare.CareAction;
        return linkedAction is not null && linkedAction.SeasonalStage?.LifecycleStage?.VarietyLifecycleId == season.BaselineLifecycleId
            ? linkedAction
            : PhiScheduleEvidence.FindAction(season, expectedCare.CareActionId);
    }

    internal async Task<Error> AssessPhiAsync(
        CropSeason season, Guid stageId, ExpectedCare expectedCare, CareAction? action, DateOnly original,
        DateOnly proposed, CancellationToken ct)
    {
        if (action is not null && !PhiScheduleRules.RequiresReview(action))
        {
            return Error.None;
        }

        var structuralChange = season.CarePlan?.Adjustments.Any(adjustment =>
            adjustment.CareActionId == expectedCare.CareActionId && adjustment.TargetCropSeasonStageId == stageId
            && adjustment.Status == CarePlanAdjustmentStatus.Applied
            && (adjustment.NewCycleIntervalDays.HasValue || adjustment.NewOneTimeDate.HasValue)) == true;
        if (!structuralChange && proposed == original)
        {
            return Error.None;
        }

        Error error;
        if (action is null)
        {
            error = structuralChange || proposed > original
                ? CropSeasonErrors.PhiEvidenceInsufficient : Error.None;
        }
        else
        {
            var basis = phiEvidence is null ? null : await phiEvidence.ReadAsync(season, action, [proposed], ct);
            error = PhiScheduleRules.AssessExecution(action, original, proposed, basis, structuralChange);
        }

        if (error != Error.None)
        {
            await RecordPhiDenialAsync(season.Id, expectedCare.Id, proposed, error, ct);
        }

        return error;
    }

    internal async Task RecordPhiDenialAsync(
        Guid seasonId, Guid expectedCareId, DateOnly proposed, Error error, CancellationToken ct)
    {
        if (phiAudit is null)
        {
            return;
        }

        await phiAudit.RecordDenialAsync(ChangeHistory.Create(
            entityType: nameof(CropSeason), entityId: seasonId, action: "Update", changedFields: "PhiDecision",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new { ExpectedCareId = expectedCareId, ExecutionDate = proposed, errorCode = error.Code }),
            reason: error.Code, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp), ct);
    }

    private static Result ReserveResource(CareTask task, InventoryItem item, decimal quantity, DateTimeOffset now,
        List<TaskResourceShortageWarningResponse> warnings)
    {
        var reservation = task.AddPlannedResource(item, quantity, now);
        if (reservation.IsFailure)
        {
            return reservation;
        }

        if (reservation.Value.ShortageWarning is { } warning)
        {
            warnings.Add(new TaskResourceShortageWarningResponse
            {
                InventoryItemId = warning.InventoryItemId,
                ShortageQuantity = warning.ShortageQuantity
            });
        }

        return Result.Success();
    }
}
