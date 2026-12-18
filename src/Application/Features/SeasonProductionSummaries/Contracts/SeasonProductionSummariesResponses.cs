namespace HQSCare.Application.Features.SeasonProductionSummaries.Contracts;

public sealed record SeasonProductionSummaryResponse(
    Guid Id,
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid OrchardId,
    string OrchardName,
    decimal TotalYield,
    DateOnly PublicationDate,
    DateTimeOffset PublishedAt,
    Guid PublishedByUserId,
    bool IsPublished,
    IReadOnlyList<SeasonProductionSummaryGradeItemResponse> SummaryGrades);

public sealed record SeasonProductionSummaryGradeItemResponse(
    Guid Id,
    Guid HarvestGradeId,
    string GradeName,
    decimal Quantity,
    decimal Percentage);

public sealed record SeasonProductionSummaryPreviewResponse(
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid OrchardId,
    string OrchardName,
    decimal TotalYield,
    int HarvestRecordsCount,
    IReadOnlyList<SeasonProductionSummaryPreviewGradeResponse> SummaryGrades);

public sealed record SeasonProductionSummaryPreviewGradeResponse(
    Guid HarvestGradeId,
    string GradeName,
    decimal Quantity,
    decimal Percentage);
