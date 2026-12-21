using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class CareTask
{
    public static Result<CareTask> CreateRoutine(
        Guid memberOrchardId,
        Guid cropSeasonId,
        Guid cropSeasonStageId,
        CareTaskTargetScope targetScope,
        DateOnly executionDate,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        CropSeason? cropSeason = null,
        CropSeasonStage? cropSeasonStage = null,
        Guid? expectedCareId = null,
        ExpectedCare? expectedCare = null,
        Guid? targetZoneId = null,
        Zone? targetZone = null,
        Guid? targetRowId = null,
        PlantingRow? targetRow = null,
        Zone? targetRowZone = null,
        Guid? targetPlantId = null,
        Plant? targetPlant = null,
        IReadOnlyCollection<Plant>? specificPlants = null,
        string? workInstructions = null,
        string? notes = null,
        int? cycleIntervalDays = null)
    {
        return Create(
            memberOrchardId,
            CareTaskType.RoutineCare,
            targetScope,
            executionDate,
            executionMethod,
            cropSeasonId: cropSeasonId,
            cropSeason: cropSeason,
            cropSeasonStageId: cropSeasonStageId,
            cropSeasonStage: cropSeasonStage,
            expectedCareId: expectedCareId,
            expectedCare: expectedCare,
            findingId: null,
            finding: null,
            chosenTreatment: null,
            targetZoneId: targetZoneId,
            targetZone: targetZone,
            targetRowId: targetRowId,
            targetRow: targetRow,
            targetRowZone: targetRowZone,
            targetPlantId: targetPlantId,
            targetPlant: targetPlant,
            specificPlants: specificPlants,
            workInstructions: workInstructions,
            notes: notes,
            cycleIntervalDays: cycleIntervalDays);
    }

    public static Result<CareTask> CreateCorrective(
        Guid memberOrchardId,
        Guid findingId,
        string chosenTreatment,
        CareTaskTargetScope targetScope,
        DateOnly executionDate,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        Finding? finding = null,
        Guid? cropSeasonId = null,
        CropSeason? cropSeason = null,
        Guid? cropSeasonStageId = null,
        CropSeasonStage? cropSeasonStage = null,
        Guid? expectedCareId = null,
        ExpectedCare? expectedCare = null,
        Guid? targetZoneId = null,
        Zone? targetZone = null,
        Guid? targetRowId = null,
        PlantingRow? targetRow = null,
        Zone? targetRowZone = null,
        Guid? targetPlantId = null,
        Plant? targetPlant = null,
        IReadOnlyCollection<Plant>? specificPlants = null,
        string? workInstructions = null,
        string? notes = null,
        int? cycleIntervalDays = null)
    {
        return Create(
            memberOrchardId,
            CareTaskType.Corrective,
            targetScope,
            executionDate,
            executionMethod,
            cropSeasonId: cropSeasonId,
            cropSeason: cropSeason,
            cropSeasonStageId: cropSeasonStageId,
            cropSeasonStage: cropSeasonStage,
            expectedCareId: expectedCareId,
            expectedCare: expectedCare,
            findingId: findingId,
            finding: finding,
            chosenTreatment: chosenTreatment,
            targetZoneId: targetZoneId,
            targetZone: targetZone,
            targetRowId: targetRowId,
            targetRow: targetRow,
            targetRowZone: targetRowZone,
            targetPlantId: targetPlantId,
            targetPlant: targetPlant,
            specificPlants: specificPlants,
            workInstructions: workInstructions,
            notes: notes,
            cycleIntervalDays: cycleIntervalDays);
    }

    public static Result<CareTask> Create(
        Guid memberOrchardId,
        CareTaskType taskType,
        CareTaskTargetScope targetScope,
        DateOnly executionDate,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        Guid? cropSeasonId = null,
        CropSeason? cropSeason = null,
        Guid? cropSeasonStageId = null,
        CropSeasonStage? cropSeasonStage = null,
        Guid? expectedCareId = null,
        ExpectedCare? expectedCare = null,
        Guid? findingId = null,
        Finding? finding = null,
        string? chosenTreatment = null,
        Guid? targetZoneId = null,
        Zone? targetZone = null,
        Guid? targetRowId = null,
        PlantingRow? targetRow = null,
        Zone? targetRowZone = null,
        Guid? targetPlantId = null,
        Plant? targetPlant = null,
        IReadOnlyCollection<Plant>? specificPlants = null,
        string? workInstructions = null,
        string? notes = null,
        int? cycleIntervalDays = null)
    {
        if (!Enum.IsDefined(taskType) || !Enum.IsDefined(targetScope) || !Enum.IsDefined(executionMethod))
        {
            return Result.Failure<CareTask>(CareTaskErrors.CrossOrchardTarget);
        }

        if (taskType == CareTaskType.RoutineCare && (!cropSeasonId.HasValue || !cropSeasonStageId.HasValue))
        {
            return Result.Failure<CareTask>(CareTaskErrors.CropSeasonRequired);
        }

        if (cropSeasonId.HasValue || cropSeason is not null)
        {
            if (cropSeason is null || cropSeason.Id != cropSeasonId ||
                !CareTaskTargetValidation.IsZone(cropSeason.Zone, cropSeason.ZoneId, memberOrchardId))
            {
                return Result.Failure<CareTask>(CareTaskErrors.CrossOrchardTarget);
            }

            if (cropSeason.Status != CropSeasonStatus.Active)
            {
                return Result.Failure<CareTask>(CareTaskErrors.CropSeasonNotActive);
            }
        }

        if ((cropSeasonStageId.HasValue || cropSeasonStage is not null) &&
            (cropSeasonStage is null || cropSeasonStage.Id != cropSeasonStageId ||
             cropSeason is null || cropSeasonStage.CropSeasonId != cropSeason.Id))
        {
            return Result.Failure<CareTask>(CareTaskErrors.CrossOrchardTarget);
        }

        if ((expectedCareId.HasValue || expectedCare is not null) &&
            (expectedCare is null || expectedCare.Id != expectedCareId ||
             cropSeasonStage is null || expectedCare.CropSeasonStageId != cropSeasonStage.Id))
        {
            return Result.Failure<CareTask>(CareTaskErrors.CrossOrchardTarget);
        }

        if (taskType == CareTaskType.Corrective && (!findingId.HasValue || string.IsNullOrWhiteSpace(chosenTreatment)))
        {
            return Result.Failure<CareTask>(CareTaskErrors.TreatmentRequired);
        }

        if (findingId.HasValue || finding is not null)
        {
            if (finding is null || finding.Id != findingId || finding.MemberOrchardId != memberOrchardId)
            {
                return Result.Failure<CareTask>(CareTaskErrors.CrossOrchardTarget);
            }

            if (finding.Status == FindingStatus.Resolved)
            {
                return Result.Failure<CareTask>(CareTaskErrors.TreatmentRequired);
            }
        }

        var target = ValidateTarget(memberOrchardId, targetScope, targetZoneId, targetZone, targetRowId, targetRow,
            targetRowZone, targetPlantId, targetPlant, specificPlants);
        if (target.IsFailure)
        {
            return Result.Failure<CareTask>(target.Error);
        }

        var normalizedTreatment = string.IsNullOrWhiteSpace(chosenTreatment) ? null : chosenTreatment.Trim();
        if (normalizedTreatment is not null && normalizedTreatment.Length > MaxChosenTreatmentLength)
        {
            normalizedTreatment = normalizedTreatment[..MaxChosenTreatmentLength];
        }

        var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (normalizedNotes is not null && normalizedNotes.Length > MaxNotesLength)
        {
            normalizedNotes = normalizedNotes[..MaxNotesLength];
        }

        var task = new CareTask(
            Guid.NewGuid(),
            memberOrchardId,
            taskType,
            targetScope,
            executionDate,
            executionMethod,
            cropSeasonId,
            cropSeasonStageId,
            expectedCareId,
            findingId,
            normalizedTreatment,
            targetZoneId,
            targetRowId,
            targetPlantId,
            workInstructions,
            normalizedNotes,
            cycleIntervalDays)
        {
            ExpectedCareOccurrenceNumber = expectedCare?.OccurrenceNumber
        };

        if (targetScope == CareTaskTargetScope.SpecificPlants && specificPlants is not null)
        {
            foreach (var plant in specificPlants)
            {
                task._targetPlants.Add(CareTaskPlant.Create(task.Id, plant.Id));
            }
        }

        if (taskType == CareTaskType.Corrective && finding is not null)
        {
            var markResult = finding.MarkUnderTreatment();
            if (markResult.IsFailure)
            {
                return Result.Failure<CareTask>(markResult.Error);
            }
        }

        return Result.Success(task);
    }

    public static Result<CareTask> CreatePendingScheduling(
        Guid memberOrchardId,
        Guid cropSeasonId,
        CropSeasonStage stage,
        ExpectedCare expectedCare)
    {
        if (memberOrchardId == Guid.Empty || cropSeasonId == Guid.Empty || stage.CropSeasonId != cropSeasonId
            || expectedCare.CropSeasonStageId != stage.Id)
        {
            return Result.Failure<CareTask>(CareTaskErrors.CrossOrchardTarget);
        }

        if (stage.Status != CropSeasonStageStatus.Active || expectedCare.EnforcementLevel != CareEnforcementLevel.Mandatory
            || expectedCare.ComplianceStatus != ExpectedCareComplianceStatus.Planned)
        {
            return Result.Failure<CareTask>(CareTaskErrors.InvalidStatusTransition);
        }

        return Result.Success(new CareTask
        {
            Id = Guid.NewGuid(),
            MemberOrchardId = memberOrchardId,
            CropSeasonId = cropSeasonId,
            CropSeasonStageId = stage.Id,
            ExpectedCareId = expectedCare.Id,
            ExpectedCareOccurrenceNumber = expectedCare.OccurrenceNumber,
            TaskType = CareTaskType.RoutineCare,
            Status = CareTaskStatus.PendingScheduling,
            IsPlanGenerated = true
        });
    }

    public Result Schedule(
        CropSeason season,
        CropSeasonStage stage,
        ExpectedCare expectedCare,
        DateOnly executionDate,
        DateOnly todayInVietnam,
        CareTaskTargetScope targetScope,
        CareTaskExecutionMethod executionMethod,
        Guid? targetZoneId = null,
        Zone? targetZone = null,
        Guid? targetRowId = null,
        PlantingRow? targetRow = null,
        Guid? targetPlantId = null,
        Plant? targetPlant = null,
        IReadOnlyCollection<Plant>? specificPlants = null,
        string? workInstructions = null,
        string? notes = null,
        int? cycleIntervalDays = null)
    {
        if (!CanSchedule(season, stage, expectedCare))
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (executionDate < todayInVietnam)
        {
            return Result.Failure(CareTaskErrors.PastExecutionDateNotAllowed);
        }

        if (!Enum.IsDefined(executionMethod) || (targetZone?.Id ?? targetPlant?.PlantPosition?.PlantingRow?.ZoneId) != season.ZoneId)
        {
            return Result.Failure(CareTaskErrors.CrossOrchardTarget);
        }

        var target = ValidateTarget(MemberOrchardId, targetScope, targetZoneId, targetZone, targetRowId, targetRow,
            targetZone, targetPlantId, targetPlant, specificPlants);
        if (target.IsFailure)
        {
            return target;
        }

        ExecutionDate = executionDate;
        ExecutionMethod = executionMethod;
        TargetScope = targetScope;
        TargetZoneId = targetZoneId;
        TargetRowId = targetRowId;
        TargetPlantId = targetPlantId;
        WorkInstructions = workInstructions;
        var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Notes = normalizedNotes is { Length: > MaxNotesLength } ? normalizedNotes[..MaxNotesLength] : normalizedNotes;
        CycleIntervalDays = cycleIntervalDays;
        if (targetScope == CareTaskTargetScope.SpecificPlants && specificPlants is not null)
        {
            _targetPlants.AddRange(specificPlants.Select(plant => CareTaskPlant.Create(Id, plant.Id)));
        }

        Status = CareTaskStatus.Scheduled;
        return Result.Success();
    }

    public bool CanSchedule(CropSeason season, CropSeasonStage stage, ExpectedCare expectedCare) =>
        Status == CareTaskStatus.PendingScheduling && IsPlanGenerated
        && season.Id == CropSeasonId && season.Status == CropSeasonStatus.Active
        && stage.Id == CropSeasonStageId && stage.CropSeasonId == season.Id && stage.Status == CropSeasonStageStatus.Active
        && expectedCare.Id == ExpectedCareId && expectedCare.CropSeasonStageId == stage.Id
        && expectedCare.OccurrenceNumber == ExpectedCareOccurrenceNumber && expectedCare.EnforcementLevel == CareEnforcementLevel.Mandatory
        && expectedCare.ComplianceStatus is not (ExpectedCareComplianceStatus.Verified or ExpectedCareComplianceStatus.ExceptionApproved);

    private static Result ValidateTarget(
        Guid memberOrchardId,
        CareTaskTargetScope targetScope,
        Guid? targetZoneId,
        Zone? targetZone,
        Guid? targetRowId,
        PlantingRow? targetRow,
        Zone? targetRowZone,
        Guid? targetPlantId,
        Plant? targetPlant,
        IReadOnlyCollection<Plant>? specificPlants)
    {
        switch (targetScope)
        {
            case CareTaskTargetScope.Zone:
                if (!targetZoneId.HasValue || targetRowId.HasValue || targetPlantId.HasValue || specificPlants is { Count: > 0 })
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!CareTaskTargetValidation.IsZone(targetZone, targetZoneId, memberOrchardId))
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                break;

            case CareTaskTargetScope.Row:
                if (!targetRowId.HasValue || targetZoneId.HasValue || targetPlantId.HasValue || specificPlants is { Count: > 0 })
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!CareTaskTargetValidation.IsRow(targetRow, targetRowId, memberOrchardId, targetRowZone))
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                break;

            case CareTaskTargetScope.Plant:
                if (!targetPlantId.HasValue || targetZoneId.HasValue || targetRowId.HasValue || specificPlants is { Count: > 0 })
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!CareTaskTargetValidation.IsPlant(targetPlant, targetPlantId, memberOrchardId))
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                break;

            case CareTaskTargetScope.SpecificPlants:
                if (!targetZoneId.HasValue || targetRowId.HasValue || targetPlantId.HasValue)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (specificPlants is null || specificPlants.Count == 0)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!CareTaskTargetValidation.IsZone(targetZone, targetZoneId, memberOrchardId))
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                var plantIds = new HashSet<Guid>();
                foreach (var plant in specificPlants)
                {
                    if (plant is null || !CareTaskTargetValidation.IsPlant(plant, plant.Id, memberOrchardId) ||
                        plant.PlantPosition!.PlantingRow!.ZoneId != targetZoneId.Value || !plantIds.Add(plant.Id))
                    {
                        return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                    }
                }

                break;

            default:
                return Result.Failure(CareTaskErrors.CrossOrchardTarget);
        }

        return Result.Success();
    }

    public Result ValidateReschedule(DateOnly newExecutionDate, DateOnly todayInVietnam)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (newExecutionDate < todayInVietnam)
        {
            return Result.Failure(CareTaskErrors.PastExecutionDateNotAllowed);
        }

        return Result.Success();
    }

    public Result Reschedule(DateOnly newExecutionDate, DateOnly todayInVietnam)
    {
        var validation = ValidateReschedule(newExecutionDate, todayInVietnam);
        if (validation.IsFailure)
        {
            return validation;
        }

        ExecutionDate = newExecutionDate;
        return Result.Success();
    }

    public Result UpdateDetails(
        string? workInstructions,
        string? notes,
        CareTaskExecutionMethod executionMethod)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure(CareTaskErrors.DetailsLockedAfterStart);
        }

        WorkInstructions = string.IsNullOrWhiteSpace(workInstructions) ? null : workInstructions.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ExecutionMethod = executionMethod;
        return Result.Success();
    }

    public Result UpdateNotes(string? notes)
    {
        if (Status is CareTaskStatus.PendingScheduling or CareTaskStatus.Verified or CareTaskStatus.Cancelled)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }
}
