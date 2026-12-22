using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Contracts;

public sealed record CareTaskCompletionRecordResponse
{
    public required DateTimeOffset CompletedAt { get; init; }
    public Guid? CompletedByWorkerId { get; init; }
    public string? CompletionNotes { get; init; }
    public required IReadOnlyList<CareTaskPhotoAttachmentResponse> Photos { get; init; }
    public string? ReworkReason { get; init; }
    public DateTimeOffset? ReworkRequestedAt { get; init; }
    public Guid? ReworkRequestedByUserId { get; init; }
}

public sealed record CareTaskDetailResponse
{
    public required Guid Id { get; init; }
    public required Guid MemberOrchardId { get; init; }
    public required CareTaskType TaskType { get; init; }
    public required CareTaskStatus Status { get; init; }
    public required CareTaskTargetScope? TargetScope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public required IReadOnlyList<Guid> SpecificPlantIds { get; init; }
    public required DateOnly? ExecutionDate { get; init; }
    public required CareTaskExecutionMethod? ExecutionMethod { get; init; }
    public bool CanSchedule { get; init; }
    public string? CareActionName { get; init; }
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public Guid? CropSeasonId { get; init; }
    public Guid? CropSeasonStageId { get; init; }
    public Guid? ExpectedCareId { get; init; }
    public int? ExpectedCareOccurrenceNumber { get; init; }
    public DateOnly? ExpectedDate { get; init; }
    public DateOnly? DueWindowStart { get; init; }
    public DateOnly? DueWindowEnd { get; init; }
    public Guid? FindingId { get; init; }
    public string? ChosenTreatment { get; init; }
    public int? CycleIntervalDays { get; init; }
    public required bool IsOverdue { get; init; }
    public required IReadOnlyList<ResourceResponse> Resources { get; init; }
    public required string RowVersion { get; init; }
    public CareTaskCompletionRecordResponse? CurrentCompletion { get; init; }
    public IReadOnlyList<CareTaskCompletionRecordResponse> CompletionHistory { get; init; } = [];
}

public sealed record CareTaskSummaryResponse
{
    public required Guid Id { get; init; }
    public required CareTaskType TaskType { get; init; }
    public required CareTaskStatus Status { get; init; }
    public required CareTaskTargetScope? TargetScope { get; init; }
    public required string? TargetDescription { get; init; }
    public required DateOnly? ExecutionDate { get; init; }
    public required CareTaskExecutionMethod? ExecutionMethod { get; init; }
    public bool CanSchedule { get; init; }
    public string? CareActionName { get; init; }
    public Guid? ExpectedCareId { get; init; }
    public int? ExpectedCareOccurrenceNumber { get; init; }
    public DateOnly? ExpectedDate { get; init; }
    public DateOnly? DueWindowStart { get; init; }
    public DateOnly? DueWindowEnd { get; init; }
    public required bool IsOverdue { get; init; }
    public string? CropSeasonName { get; init; }
    public string? CropSeasonStageName { get; init; }
    public required int PlannedResourceCount { get; init; }
    public required string RowVersion { get; init; }
}

public sealed record ExecutedCareTaskResponse(
    Guid TaskId,
    CareTaskType TaskType,
    CareTaskStatus Status,
    CareTaskExecutionMethod ExecutionMethod,
    CareTaskTargetScope TargetScope,
    DateOnly ExecutionDate,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VerifiedAt,
    Guid? CropSeasonId,
    string? CropSeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid? RowId,
    string? RowName,
    Guid? PlantId,
    int? PlantPositionCode,
    int? TargetPlantCount,
    int WorkerCount,
    decimal? TotalLaborCost);

public sealed record ResourceResponse
{
    public required Guid InventoryItemId { get; init; }
    public required string InventoryItemName { get; init; }
    public required InventoryItemType ItemType { get; init; }
    public required string UnitName { get; init; }
    public required decimal PlannedQuantity { get; init; }
    public required decimal ReservedQuantity { get; init; }
    public required bool IsShortage { get; init; }
    public required decimal ShortageQuantity { get; init; }
}
