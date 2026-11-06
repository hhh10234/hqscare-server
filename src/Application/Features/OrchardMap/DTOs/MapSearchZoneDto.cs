namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchZoneDto(
    Guid Id,
    string ZoneCode,
    string ZoneName,
    GeoJsonPolygonDto Polygon);

