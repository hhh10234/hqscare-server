namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record AdjustCarePlanRequestDto
{
    public Guid? CareActionId { get; init; }
    public string? AdjustedRule { get; init; }
    public string? Reason { get; init; }
    public DateOnly? EffectiveDate { get; init; }
    public int? NewCycleIntervalDays { get; init; }
    public DateOnly? NewOneTimeDate { get; init; }
    public string? RowVersion { get; init; }
}
