namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantPositionHistoryDto(
    PlantLocationDto Location,
    IReadOnlyList<PlantPositionHistoryItemDto> Plants,
    int PlantCount,
    bool IsPositionDeleted = false);

