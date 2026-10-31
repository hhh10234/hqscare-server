namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record OrchardMapLayersDto(
    IReadOnlyList<MapZoneDto> Zones,
    IReadOnlyList<MapRowDto> Rows,
    IReadOnlyList<MapPositionDto> Positions,
    IReadOnlyList<OrchardMapLayer> TruncatedLayers);
