using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record OrchardMapDto(
    Guid OrchardId,
    string OrchardCode,
    string OrchardName,
    OrchardStatus Status,
    bool HasBoundary,
    GeoJsonPolygonDto? Boundary,
    IReadOnlyList<MapZoneDto> Zones,
    IReadOnlyList<MapRowDto> Rows,
    IReadOnlyList<MapPositionDto> Positions,
    IReadOnlyList<OrchardMapLayer> TruncatedLayers);
