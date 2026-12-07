using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed record TaskResourceVerificationInput(
    Guid InventoryItemId,
    InventoryItem InventoryItem,
    decimal? ActualQuantityUsed = null,
    decimal? ReturnedQuantity = null,
    decimal? DamagedQuantity = null,
    decimal? LostQuantity = null)
{
    public static TaskResourceVerificationInput ForMaterial(
        InventoryItem inventoryItem,
        decimal actualQuantityUsed) =>
        new(inventoryItem.Id, inventoryItem, ActualQuantityUsed: actualQuantityUsed);

    public static TaskResourceVerificationInput ForTool(
        InventoryItem inventoryItem,
        decimal returnedQuantity,
        decimal damagedQuantity,
        decimal lostQuantity) =>
        new(
            inventoryItem.Id,
            inventoryItem,
            ActualQuantityUsed: null,
            ReturnedQuantity: returnedQuantity,
            DamagedQuantity: damagedQuantity,
            LostQuantity: lostQuantity);
}

public sealed class CareTask : BaseAuditableEntity
{
    private static readonly IReadOnlyList<TaskCompletionRecord> _emptyCompletionHistory =
        Array.AsReadOnly(Array.Empty<TaskCompletionRecord>());

    private readonly List<CareTaskPlant> _targetPlants = [];
    private readonly List<CareTaskWorker> _assignedWorkers = [];
    private readonly List<TaskResource> _resources = [];
    private readonly List<ProgressUpdate> _progressUpdates = [];

    private CareTask()
    {
    }

    private CareTask(
        Guid id,
        Guid memberOrchardId,
        CareTaskType taskType,
        CareTaskTargetScope targetScope,
        DateOnly executionDate,
        CareTaskExecutionMethod executionMethod,
        Guid? cropSeasonId,
        Guid? cropSeasonStageId,
        Guid? expectedCareId,
        Guid? findingId,
        string? chosenTreatment,
        Guid? targetZoneId,
        Guid? targetRowId,
        Guid? targetPlantId,
        string? workInstructions,
        string? notes,
        int? cycleIntervalDays)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        TaskType = taskType;
        TargetScope = targetScope;
        ExecutionDate = executionDate;
        ExecutionMethod = executionMethod;
        CropSeasonId = cropSeasonId;
        CropSeasonStageId = cropSeasonStageId;
        ExpectedCareId = expectedCareId;
        FindingId = findingId;
        ChosenTreatment = string.IsNullOrWhiteSpace(chosenTreatment) ? null : chosenTreatment.Trim();
        TargetZoneId = targetZoneId;
        TargetRowId = targetRowId;
        TargetPlantId = targetPlantId;
        WorkInstructions = string.IsNullOrWhiteSpace(workInstructions) ? null : workInstructions.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Status = CareTaskStatus.Scheduled;
        CycleIntervalDays = cycleIntervalDays;
        IsInvitationActive = false;
        CompletionPayload = null;
    }

    public const int MaxNotesLength = 1000;
    public const int MaxReworkReasonLength = 500;
    public const int MaxCancellationReasonLength = 500;
    public const int MaxChosenTreatmentLength = 500;
    public const int MaxInvitationTokenHashLength = 128;
    public const int MaxLaborCostNoteLength = 500;
    public const int MaxLaborCostCorrectionReasonLength = 500;
    public const decimal MaxTotalLaborCost = 9999999999999999.99m;

    public Guid MemberOrchardId { get; private set; }

    public Guid? CropSeasonId { get; private set; }

    public CareTaskType TaskType { get; private set; }

    public CareTaskTargetScope? TargetScope { get; private set; }

    public Guid? TargetZoneId { get; private set; }

    public Guid? TargetRowId { get; private set; }

    public Guid? TargetPlantId { get; private set; }

    public Guid? ExpectedCareId { get; private set; }

    public int? ExpectedCareOccurrenceNumber { get; private set; }

    public bool IsPlanGenerated { get; private set; }

    public Guid? CropSeasonStageId { get; private set; }

    public Guid? FindingId { get; private set; }

    public DateOnly? ExecutionDate { get; private set; }

    public string? WorkInstructions { get; private set; }

    public string? Notes { get; private set; }

    public CareTaskExecutionMethod? ExecutionMethod { get; private set; }

    public CareTaskStatus Status { get; private set; } = CareTaskStatus.Scheduled;

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public Guid? VerifiedByUserId { get; private set; }

    public string? ReworkReason { get; private set; }

    public string? CancellationReason { get; private set; }

    public string? ChosenTreatment { get; private set; }

    public string? InvitationTokenHash { get; private set; }

    public string? InvitationProtectedToken { get; private set; }

    public bool IsInvitationActive { get; private set; }

    public TaskCompletionPayload? CompletionPayload { get; private set; }

    public long CompletionRevision { get; private set; }

    public TaskCompletionRecord? CurrentCompletion => CompletionPayload?.Current;

    public IReadOnlyList<TaskCompletionRecord> CompletionHistory =>
        CompletionPayload?.History ?? _emptyCompletionHistory;

    public decimal? TotalLaborCost { get; private set; }

    public string? LaborCostNote { get; private set; }

    public int? CycleIntervalDays { get; private set; }

    public DateOnly? NextExpectedDate { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public Zone? TargetZone { get; private set; }

    public PlantingRow? TargetRow { get; private set; }

    public Plant? TargetPlant { get; private set; }

    public CropSeason? CropSeason { get; private set; }

    public CropSeasonStage? CropSeasonStage { get; private set; }

    public ExpectedCare? ExpectedCare { get; private set; }

    public Finding? Finding { get; private set; }

    public User? VerifiedByUser { get; private set; }

    public IReadOnlyCollection<CareTaskPlant> TargetPlants => _targetPlants.AsReadOnly();

    public IReadOnlyCollection<CareTaskWorker> AssignedWorkers => _assignedWorkers.AsReadOnly();

    public IReadOnlyCollection<TaskResource> Resources => _resources.AsReadOnly();

    public IReadOnlyCollection<ProgressUpdate> ProgressUpdates => _progressUpdates.AsReadOnly();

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

    public Result Reschedule(DateOnly newExecutionDate, DateOnly todayInVietnam)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (newExecutionDate < todayInVietnam)
        {
            return Result.Failure(CareTaskErrors.PastExecutionDateNotAllowed);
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

    public Result ActivateInvitation(string tokenHash, string protectedToken)
    {
        if (Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure(CareTaskErrors.InvitationNotAllowed);
        }

        if (ExecutionMethod != CareTaskExecutionMethod.Worker)
        {
            return Result.Failure(CareTaskErrors.InvitationNotAllowed);
        }

        if (string.IsNullOrWhiteSpace(tokenHash) || string.IsNullOrWhiteSpace(protectedToken))
        {
            return Result.Failure(CareTaskErrors.InvitationInvalid);
        }

        InvitationTokenHash = tokenHash.Trim();
        InvitationProtectedToken = protectedToken.Trim();
        IsInvitationActive = true;
        return Result.Success();
    }

    public void DeactivateInvitation()
    {
        IsInvitationActive = false;
    }

    public Result<CareTaskWorker> JoinWorker(Worker worker, DateTimeOffset joinedAt)
    {
        if (Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.InvalidStatusTransition);
        }

        if (!IsInvitationActive)
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.InvitationInvalid);
        }

        if (worker.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.CrossOrchardTarget);
        }

        if (_assignedWorkers.Any(w => w.WorkerId == worker.Id))
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.DuplicateAssignment);
        }

        var careTaskWorker = CareTaskWorker.Create(Id, worker.Id, joinedAt);
        _assignedWorkers.Add(careTaskWorker);
        return Result.Success(careTaskWorker);
    }

    public Result<TaskResourceReservationOutcome> AddPlannedResource(
        InventoryItem inventoryItem,
        decimal plannedQuantity,
        DateTimeOffset occurredAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (inventoryItem is null || inventoryItem.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.CrossOrchardTarget);
        }

        if (_resources.Any(r => r.InventoryItemId == inventoryItem.Id))
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.DuplicateAssignment);
        }

        var validation = TaskResourceInventoryPlan.Validate(inventoryItem, plannedQuantity, 0m);
        if (validation.IsFailure)
        {
            return Result.Failure<TaskResourceReservationOutcome>(validation.Error);
        }

        decimal own = inventoryItem.ItemType == InventoryItemType.ReusableTool
            ? Math.Min(plannedQuantity, inventoryItem.AvailableQuantity)
            : plannedQuantity;
        var resourceResult = TaskResource.Create(Id, inventoryItem.Id, plannedQuantity, own);
        if (resourceResult.IsFailure)
        {
            return Result.Failure<TaskResourceReservationOutcome>(resourceResult.Error);
        }

        ReserveInventory(inventoryItem, own, occurredAt);
        _resources.Add(resourceResult.Value);
        return Result.Success(CreateReservationOutcome(resourceResult.Value, inventoryItem));
    }

    private static void ReserveInventory(InventoryItem item, decimal quantity, DateTimeOffset at)
    {
        if (quantity == 0m)
        {
            return;
        }

        if (item.ItemType == InventoryItemType.ReusableTool)
        {
            TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Available, ToolStatus.Reserved, quantity, at);
        }
        else
        {
            TaskResourceInventoryPlan.RequireSuccess(item.ReserveMaterial(quantity));
        }
    }

    private static TaskResourceReservationOutcome CreateReservationOutcome(TaskResource resource, InventoryItem item)
    {
        decimal shortage = item.ItemType == InventoryItemType.ReusableTool
            ? resource.PlannedQuantity - resource.ReservedQuantity
            : Math.Max(0m, -item.MaterialAvailableQuantity);
        return new TaskResourceReservationOutcome(resource,
            shortage > 0m ? new TaskResourceShortageWarning(item.Id, shortage) : null);
    }

    public Result<TaskResourceReservationOutcome> UpdatePlannedResourceQuantity(
        InventoryItem inventoryItem,
        decimal newPlannedQuantity,
        DateTimeOffset occurredAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (inventoryItem is null || inventoryItem.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.CrossOrchardTarget);
        }

        var resource = _resources.FirstOrDefault(r => r.InventoryItemId == inventoryItem.Id);
        if (resource is null)
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.NotFound(Id));
        }

        var validation = TaskResourceInventoryPlan.Validate(inventoryItem, resource.PlannedQuantity, resource.ReservedQuantity);
        if (validation.IsFailure)
        {
            return Result.Failure<TaskResourceReservationOutcome>(validation.Error);
        }

        if (newPlannedQuantity <= 0m ||
            (inventoryItem.ItemType == InventoryItemType.ReusableTool && !TaskResourceInventoryPlan.IsWhole(newPlannedQuantity)))
        {
            return Result.Failure<TaskResourceReservationOutcome>(CareTaskErrors.InvalidResourceQuantity);
        }

        decimal delta = newPlannedQuantity - resource.PlannedQuantity;
        decimal own = resource.ReservedQuantity;
        if (delta > 0m)
        {
            decimal additional = inventoryItem.ItemType == InventoryItemType.ReusableTool
                ? Math.Min(delta, inventoryItem.AvailableQuantity)
                : delta;
            ReserveInventory(inventoryItem, additional, occurredAt);
            TaskResourceInventoryPlan.RequireSuccess(resource.UpdatePlannedQuantity(newPlannedQuantity));
            resource.SetReservedQuantity(own + additional);
        }
        else
        {
            decimal release = Math.Max(0m, own - newPlannedQuantity);
            TaskResourceInventoryPlan.Release(inventoryItem, release, occurredAt);
            resource.SetReservedQuantity(own - release);
            TaskResourceInventoryPlan.RequireSuccess(resource.UpdatePlannedQuantity(newPlannedQuantity));
        }

        return Result.Success(CreateReservationOutcome(resource, inventoryItem));
    }

    public Result RemovePlannedResource(InventoryItem inventoryItem, DateTimeOffset occurredAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure(CareTaskErrors.DetailsLockedAfterStart);
        }

        if (inventoryItem.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure(CareTaskErrors.CrossOrchardTarget);
        }

        var resource = _resources.FirstOrDefault(r => r.InventoryItemId == inventoryItem.Id);
        if (resource is null)
        {
            return Result.Failure(CareTaskErrors.NotFound(Id));
        }

        var validation = TaskResourceInventoryPlan.Validate(inventoryItem, resource.PlannedQuantity, resource.ReservedQuantity);
        if (validation.IsFailure)
        {
            return validation;
        }

        TaskResourceInventoryPlan.Release(inventoryItem, resource.ReservedQuantity, occurredAt);
        resource.SetReservedQuantity(0m);

        _resources.Remove(resource);
        return Result.Success();
    }

    public Result Start(DateTimeOffset startedAt)
    {
        if (Status != CareTaskStatus.Scheduled)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        Status = CareTaskStatus.InProgress;
        StartedAt = startedAt;
        return Result.Success();
    }

    public Result<ProgressUpdate> AddProgress(
        Guid? workerId,
        DateTimeOffset updateTime,
        string note,
        ProgressIssue issueFlag = ProgressIssue.None)
    {
        if (Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<ProgressUpdate>(CareTaskErrors.InvalidStatusTransition);
        }

        var progressResult = ProgressUpdate.Create(Id, workerId, updateTime, note, issueFlag);
        if (progressResult.IsFailure)
        {
            return Result.Failure<ProgressUpdate>(progressResult.Error);
        }

        if (Status == CareTaskStatus.Scheduled)
        {
            Status = CareTaskStatus.InProgress;
            StartedAt ??= updateTime;
        }

        _progressUpdates.Add(progressResult.Value);
        return Result.Success(progressResult.Value);
    }

    public Result ReportCompletion(
        DateTimeOffset completedAt,
        IEnumerable<Guid>? photoAttachmentIds,
        string? completionNotes = null,
        Guid? actingWorkerId = null)
    {
        if (Status != CareTaskStatus.InProgress)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        var recordResult = TaskCompletionRecord.Create(
            completedAt,
            actingWorkerId,
            completionNotes,
            photoAttachmentIds);

        if (recordResult.IsFailure)
        {
            return Result.Failure(recordResult.Error);
        }

        CompletionPayload = new TaskCompletionPayload(
            recordResult.Value,
            CompletionPayload?.History ?? []);

        Status = CareTaskStatus.Completed;
        CompletedAt = completedAt;
        IsInvitationActive = false;
        CompletionRevision = checked(CompletionRevision + 1);

        return Result.Success();
    }

    public Result RequestRework(
        Guid actorUserId,
        Guid orchardOwnerUserId,
        string reworkReason,
        DateTimeOffset requestedAt)
    {
        if (actorUserId == Guid.Empty || orchardOwnerUserId == Guid.Empty || actorUserId != orchardOwnerUserId)
        {
            return Result.Failure(CareTaskErrors.OnlyOwnerCanVerify);
        }

        if (Status != CareTaskStatus.Completed || CurrentCompletion is null)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (string.IsNullOrWhiteSpace(reworkReason))
        {
            return Result.Failure(CareTaskErrors.ReworkReasonRequired);
        }

        var stampedRecord = CurrentCompletion.MarkReworkRequested(
            reworkReason.Trim(),
            requestedAt,
            actorUserId);

        var updatedHistory = CompletionHistory.Append(stampedRecord).ToArray();
        CompletionPayload = new TaskCompletionPayload(current: null, updatedHistory);

        Status = CareTaskStatus.InProgress;
        ReworkReason = reworkReason.Trim();
        IsInvitationActive = ExecutionMethod == CareTaskExecutionMethod.Worker;
        CompletionRevision = checked(CompletionRevision + 1);

        return Result.Success();
    }

    public Result Verify(
        Guid actorUserId,
        Guid orchardOwnerUserId,
        DateTimeOffset verifiedAt,
        IReadOnlyCollection<TaskResourceVerificationInput>? resourceVerifications = null,
        DateOnly? actualVerifiedDate = null,
        decimal? totalLaborCost = null)
    {
        if (actorUserId == Guid.Empty || orchardOwnerUserId == Guid.Empty || actorUserId != orchardOwnerUserId)
        {
            return Result.Failure(CareTaskErrors.OnlyOwnerCanVerify);
        }

        if (Status != CareTaskStatus.Completed || CurrentCompletion is null)
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (totalLaborCost.HasValue && totalLaborCost.Value < 0m)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        if (_resources.Count > 0 && resourceVerifications is null)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        if (resourceVerifications is not null && resourceVerifications.Count != _resources.Count)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        var verificationMap = new Dictionary<Guid, TaskResourceVerificationInput>();
        if (resourceVerifications is not null)
        {
            foreach (var input in resourceVerifications)
            {
                if (input is null || input.InventoryItem is null)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (input.InventoryItemId == Guid.Empty || input.InventoryItem.Id != input.InventoryItemId)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (input.InventoryItem.MemberOrchardId != MemberOrchardId)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!verificationMap.TryAdd(input.InventoryItemId, input))
                {
                    return Result.Failure(CareTaskErrors.DuplicateAssignment);
                }
            }
        }

        // Validate all resources before mutating any aggregate
        foreach (var resource in _resources)
        {
            if (!verificationMap.TryGetValue(resource.InventoryItemId, out var input))
            {
                return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
            }

            var item = input.InventoryItem;
            var validation = TaskResourceInventoryPlan.Validate(item, resource.PlannedQuantity, resource.ReservedQuantity);
            if (validation.IsFailure)
            {
                return validation;
            }

            if (item.ItemType == InventoryItemType.ConsumableMaterial)
            {
                if (!input.ActualQuantityUsed.HasValue || input.ActualQuantityUsed.Value < 0m)
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }
            }
            else if (item.ItemType == InventoryItemType.ReusableTool)
            {
                if (!input.ReturnedQuantity.HasValue || input.ReturnedQuantity.Value < 0m ||
                    !input.DamagedQuantity.HasValue || input.DamagedQuantity.Value < 0m ||
                    !input.LostQuantity.HasValue || input.LostQuantity.Value < 0m)
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }

                if (!TaskResourceInventoryPlan.IsWhole(input.ReturnedQuantity.Value) ||
                    !TaskResourceInventoryPlan.IsWhole(input.DamagedQuantity.Value) ||
                    !TaskResourceInventoryPlan.IsWhole(input.LostQuantity.Value))
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }

                if ((input.ReturnedQuantity.Value + input.DamagedQuantity.Value + input.LostQuantity.Value) != resource.PlannedQuantity)
                {
                    return Result.Failure(CareTaskErrors.ToolQuantityMismatch);
                }

                decimal shortage = resource.PlannedQuantity - resource.ReservedQuantity;
                if (shortage > 0m && item.AvailableQuantity < shortage)
                {
                    return Result.Failure(InventoryItemErrors.InsufficientSourcePool);
                }
            }
        }

        // Apply inventory reconciliation atomically
        foreach (var resource in _resources)
        {
            var input = verificationMap[resource.InventoryItemId];
            var item = input.InventoryItem;
            decimal? costBasis = item.WeightedAverageCost;

            if (item.ItemType == InventoryItemType.ConsumableMaterial)
            {
                decimal actualUsed = input.ActualQuantityUsed!.Value;

                // Release 100% of this task's own reservation
                if (resource.ReservedQuantity > 0m)
                {
                    TaskResourceInventoryPlan.Release(item, resource.ReservedQuantity, verifiedAt);
                    resource.SetReservedQuantity(0m);
                }

                // Deduct ActualQuantityUsed from OnHandQuantity
                if (actualUsed > 0m)
                {
                    TaskResourceInventoryPlan.RequireSuccess(item.ConsumeMaterial(
                        actualUsed,
                        verifiedAt,
                        MovementSourceType.TaskUsage,
                        Id,
                        "CareTask verification consumption"));
                }

                TaskResourceInventoryPlan.RequireSuccess(resource.RecordMaterialVerification(actualUsed, costBasis));
            }
            else if (item.ItemType == InventoryItemType.ReusableTool)
            {
                decimal returned = input.ReturnedQuantity!.Value;
                decimal damaged = input.DamagedQuantity!.Value;
                decimal lost = input.LostQuantity!.Value;
                decimal own = resource.ReservedQuantity;
                decimal shortage = resource.PlannedQuantity - own;

                if (shortage > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Available, ToolStatus.Reserved, shortage, verifiedAt);
                }

                if (returned > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Reserved, ToolStatus.Available, returned, verifiedAt);
                }

                if (damaged > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Reserved, ToolStatus.Damaged, damaged, verifiedAt);
                }

                if (lost > 0m)
                {
                    TaskResourceInventoryPlan.MoveTool(item, ToolStatus.Reserved, ToolStatus.Lost, lost, verifiedAt);
                }

                resource.SetReservedQuantity(0m);
                TaskResourceInventoryPlan.RequireSuccess(resource.RecordToolVerification(returned, damaged, lost, costBasis));
            }
        }

        if (CycleIntervalDays.HasValue && CycleIntervalDays.Value > 0)
        {
            DateOnly baseDate = actualVerifiedDate
                ?? DateOnly.FromDateTime(verifiedAt.ToOffset(TimeSpan.FromHours(7)).DateTime);
            NextExpectedDate = baseDate.AddDays(CycleIntervalDays.Value);
        }

        Status = CareTaskStatus.Verified;
        VerifiedAt = verifiedAt;
        VerifiedByUserId = actorUserId;
        TotalLaborCost = totalLaborCost;
        IsInvitationActive = false;

        return Result.Success();
    }

    public Result RecordLaborCost(decimal totalLaborCost, string? laborCostNote, string? correctionReason)
    {
        var note = string.IsNullOrWhiteSpace(laborCostNote) ? null : laborCostNote.Trim();
        var reason = string.IsNullOrWhiteSpace(correctionReason) ? null : correctionReason.Trim();

        if (totalLaborCost < 0m
            || totalLaborCost > MaxTotalLaborCost
            || decimal.Round(totalLaborCost, 2, MidpointRounding.ToEven) != totalLaborCost
            || (note is not null && note.Length > MaxLaborCostNoteLength)
            || (reason is not null && reason.Length > MaxLaborCostCorrectionReasonLength))
        {
            return Result.Failure(CareTaskErrors.InvalidLaborCost);
        }

        if (Status is not (CareTaskStatus.Completed or CareTaskStatus.Verified))
        {
            return Result.Failure(CareTaskErrors.LaborCostNotAllowed);
        }

        if (TotalLaborCost.HasValue)
        {
            if (reason is null)
            {
                return Result.Failure(CareTaskErrors.LaborCostCorrectionReasonRequired);
            }

            if (TotalLaborCost.Value == totalLaborCost && string.Equals(LaborCostNote, note, StringComparison.Ordinal))
            {
                return Result.Failure(CareTaskErrors.LaborCostUnchanged);
            }
        }

        // Zero is a valid recorded labor cost; null means not recorded yet. Costs set during verification also count as recorded.
        TotalLaborCost = totalLaborCost;
        LaborCostNote = note;

        return Result.Success();
    }

    public Result Cancel(
        string cancellationReason,
        DateTimeOffset cancelledAt,
        IEnumerable<InventoryItem>? inventoryItems = null)
    {
        if (Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure(CareTaskErrors.InvalidStatusTransition);
        }

        if (string.IsNullOrWhiteSpace(cancellationReason))
        {
            return Result.Failure(CareTaskErrors.CancellationReasonRequired);
        }

        var itemMap = new Dictionary<Guid, InventoryItem>();
        if (inventoryItems is not null)
        {
            foreach (var item in inventoryItems)
            {
                if (item is null || item.MemberOrchardId != MemberOrchardId)
                {
                    return Result.Failure(CareTaskErrors.CrossOrchardTarget);
                }

                if (!itemMap.TryAdd(item.Id, item))
                {
                    return Result.Failure(CareTaskErrors.DuplicateAssignment);
                }
            }
        }

        var resourcesToRelease = _resources.Where(r => r.ReservedQuantity > 0m).ToList();
        if (resourcesToRelease.Count > 0)
        {
            if (inventoryItems is null)
            {
                return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
            }

            foreach (var resource in resourcesToRelease)
            {
                if (!itemMap.TryGetValue(resource.InventoryItemId, out var item))
                {
                    return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
                }

                var validation = TaskResourceInventoryPlan.Validate(item, resource.PlannedQuantity, resource.ReservedQuantity);
                if (validation.IsFailure)
                {
                    return validation;
                }
            }

            foreach (var resource in resourcesToRelease)
            {
                var item = itemMap[resource.InventoryItemId];
                TaskResourceInventoryPlan.Release(item, resource.ReservedQuantity, cancelledAt);
                resource.SetReservedQuantity(0m);
            }
        }

        Status = CareTaskStatus.Cancelled;
        CancellationReason = cancellationReason.Trim();
        IsInvitationActive = false;

        return Result.Success();
    }
}
