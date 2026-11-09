namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record CropSeasonDetailDto
{
    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public Guid ZoneId { get; init; }
    public string ZoneName { get; init; } = string.Empty;
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string SeasonName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateOnly StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
    public Guid CurrentLifecycleStageId { get; init; }
    public string CurrentLifecycleStageName { get; init; } = string.Empty;
    public Guid BaselineLifecycleId { get; init; }
    public int BaselineLifecycleVersion { get; init; }
    public Guid InitialSeasonalStageId { get; init; }
    public bool HasCarePlan { get; init; }
    public IReadOnlyList<CropSeasonStageDto> Stages { get; init; } = [];
    public string RowVersion { get; init; } = string.Empty;
}
