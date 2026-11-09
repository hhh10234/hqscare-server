namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record CreateCropSeasonRequestDto
{
    public Guid? MemberOrchardId { get; init; }
    public Guid? ZoneId { get; init; }
    public Guid? VarietyId { get; init; }
    public Guid? CurrentLifecycleStageId { get; init; }
    public Guid? BaselineLifecycleId { get; init; }
    public Guid? InitialSeasonalStageId { get; init; }
    public string? SeasonName { get; init; }
    public DateOnly? StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
}
