using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CareTaskSummaryDto
{
    public required Guid Id { get; init; }
    public required CareTaskType TaskType { get; init; }
    public required CareTaskStatus Status { get; init; }
    public required CareTaskTargetScope? TargetScope { get; init; }
    public required string? TargetDescription { get; init; }
    public required DateOnly? ExecutionDate { get; init; }
    public required CareTaskExecutionMethod? ExecutionMethod { get; init; }
    public bool CanSchedule { get; init; }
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
