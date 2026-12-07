namespace HQSCare.Application.Features.CareSchedule.DTOs;

public sealed record CareScheduleItemDto
{
    public Guid Id { get; init; }
    public string ItemKind { get; init; } = string.Empty;
    public DateOnly ScheduledDate { get; init; }
    public string Status { get; init; } = string.Empty;
    public string OperationalState { get; init; } = string.Empty;
    public bool IsOverdue { get; init; }
    public bool IsDue { get; init; }
    public bool IsWaitingVerification { get; init; }
    public string? TaskType { get; init; }
    public Guid? CareActionId { get; init; }
    public string? CareActionName { get; init; }
    public Guid? CropSeasonId { get; init; }
    public string? CropSeasonName { get; init; }
    public Guid? CropSeasonStageId { get; init; }
    public string? CropSeasonStageName { get; init; }
    public string TargetScope { get; init; } = string.Empty;
    public string? TargetDescription { get; init; }
    public string? ExecutionMethod { get; init; }
    public Guid? ExpectedCareId { get; init; }
    public Guid? PendingCareTaskId { get; init; }
    public string? RowVersion { get; init; }
    public string? EnforcementLevel { get; init; }
    public DateOnly? DueWindowStart { get; init; }
    public DateOnly? DueWindowEnd { get; init; }
    public string? ComplianceStatus { get; init; }
}
