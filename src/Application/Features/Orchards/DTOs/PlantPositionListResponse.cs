namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PlantPositionListItemDto(
    Guid Id,
    int PositionCode,
    PositionCoordinatesDto Coordinates,
    bool HasPlant,
    string RowVersion);

public sealed record PlantPositionListResponse(
    Guid RowId,
    int RowCount,
    IReadOnlyList<PlantPositionListItemDto> Positions);
