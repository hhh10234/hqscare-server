namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PlantPositionPreviewResponse(
    string Mode,
    int Count,
    string LayoutSnapshotToken,
    IReadOnlyList<PositionPreviewDto> Positions,
    int SurplusCount,
    IReadOnlyList<Guid> SurplusPositionIds,
    bool CannotReduceDueToHistory,
    bool CannotRegenerateDueToPlants,
    PlantPositionBoundingBoxDto? BoundingBox);
