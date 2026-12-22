using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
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

public sealed partial class CareTask : BaseAuditableEntity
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
}
