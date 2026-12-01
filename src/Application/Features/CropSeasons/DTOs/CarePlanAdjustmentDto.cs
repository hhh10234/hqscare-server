namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record CarePlanAdjustmentDto
{
    public Guid AdjustmentId { get; init; }
    public Guid CareActionId { get; init; }
    public Guid TargetStageId { get; init; }
    public string OriginalRule { get; init; } = string.Empty;
    public string AdjustedRule { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public DateOnly EffectiveDate { get; init; }
    public int? NewCycleIntervalDays { get; init; }
    public DateOnly? NewOneTimeDate { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset? AppliedAt { get; init; }
    public DateOnly? AppliedExpectedDate { get; init; }
    public DateOnly? AnchorVerifiedDate { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
