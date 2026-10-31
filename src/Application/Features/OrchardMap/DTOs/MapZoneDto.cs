namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapZoneDto(
    Guid Id,
    string ZoneCode,
    string ZoneName,
    GeoJsonPolygonDto Polygon,
    int CareAttentionCount,
    int UnresolvedFindingCount);

