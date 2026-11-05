using HQSCare.Application.Features.Orchards.DTOs;

namespace HQSCare.Api.Controllers;

public sealed record ConfigureBoundaryRequest(
    GeoJsonPolygonDto Boundary,
    string RowVersion);

public sealed record CreateZoneRequest(
    string? ZoneCode,
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon);

public sealed record UpdateZoneRequest(
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon,
    string RowVersion);
