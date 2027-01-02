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
    bool IsPublished);

public sealed record SeasonProductionSummaryPreviewResponse(
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid OrchardId,
    string OrchardName,
    decimal TotalYield,
    int HarvestRecordsCount);
