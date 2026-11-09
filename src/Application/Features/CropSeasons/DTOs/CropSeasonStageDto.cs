namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record CropSeasonStageDto
{
    public Guid StageId { get; init; }
    public string StageName { get; init; } = string.Empty;
    public int StageOrder { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateOnly? StartDate { get; init; }
    public DateOnly ExpectedReviewDate { get; init; }
    public IReadOnlyList<ExpectedCareDto> ExpectedCares { get; init; } = [];
}
