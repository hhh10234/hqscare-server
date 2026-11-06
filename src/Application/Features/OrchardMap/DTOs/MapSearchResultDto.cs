namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchResultDto(
    bool HasBoundary,
    IReadOnlyList<MapSearchZoneDto> Zones,
    IReadOnlyList<MapSearchRowDto> Rows,
    IReadOnlyList<MapSearchPositionDto> Positions,
    IReadOnlyList<MapSearchPlantDto> Plants,
    IReadOnlyList<OrchardObjectType> TruncatedTypes);

