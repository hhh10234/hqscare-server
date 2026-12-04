namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchZoneDto(
    Guid Id,
    string ZoneName,
    GeoJsonPolygonDto Polygon);

