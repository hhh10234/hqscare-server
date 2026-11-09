namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record CropSeasonSummaryDto
{
    public Guid Id { get; init; }
    public string SeasonName { get; init; } = string.Empty;
    public Guid ZoneId { get; init; }
    public string ZoneName { get; init; } = string.Empty;
    public string VarietyName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateOnly StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
    public bool HasCarePlan { get; init; }
    public string? ActiveStageName { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}
