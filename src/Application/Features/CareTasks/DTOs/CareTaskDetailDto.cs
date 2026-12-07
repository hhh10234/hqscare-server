using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CareTaskDetailDto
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
    public required IReadOnlyList<ResourceDto> Resources { get; init; }
    public required string RowVersion { get; init; }
    public CareTaskCompletionRecordDto? CurrentCompletion { get; init; }
    public IReadOnlyList<CareTaskCompletionRecordDto> CompletionHistory { get; init; } = [];
}
