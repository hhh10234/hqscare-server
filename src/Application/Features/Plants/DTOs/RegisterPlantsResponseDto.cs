namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record RegisterPlantsResponseDto(
    int RegisteredCount,
    IReadOnlyList<Guid> RegisteredPlantIds,
    IReadOnlyList<Guid> RegisteredPositionIds,
    int SkippedOccupiedCount,
    IReadOnlyList<Guid> SkippedOccupiedPositionIds
);
