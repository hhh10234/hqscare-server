namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record ApplySeasonalCarePlanRequestDto
{
    public string? RowVersion { get; init; }
    public IReadOnlyDictionary<Guid, DateOnly>? OneTimeDates { get; init; }
    public IReadOnlyDictionary<Guid, DateOnly>? ExpectedReviewDates { get; init; }
}
