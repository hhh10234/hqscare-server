namespace HQSCare.Application.Features.SeasonProductionSummaries.DTOs;

public sealed record SeasonProductionSummaryPreviewDto(
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid OrchardId,
    string OrchardName,
    decimal TotalYield,
    int HarvestRecordsCount,
    IReadOnlyList<SeasonProductionSummaryPreviewGradeDto> SummaryGrades);

public sealed record SeasonProductionSummaryPreviewGradeDto(
    Guid HarvestGradeId,
    string GradeName,
    decimal Quantity,
    decimal Percentage);
