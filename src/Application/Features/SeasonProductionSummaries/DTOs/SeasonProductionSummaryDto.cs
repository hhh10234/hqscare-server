namespace HQSCare.Application.Features.SeasonProductionSummaries.DTOs;

public sealed record SeasonProductionSummaryDto(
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
    IReadOnlyList<SeasonProductionSummaryGradeItemDto> SummaryGrades);

public sealed record SeasonProductionSummaryGradeItemDto(
    Guid Id,
    Guid HarvestGradeId,
    string GradeName,
    decimal Quantity,
    decimal Percentage);
