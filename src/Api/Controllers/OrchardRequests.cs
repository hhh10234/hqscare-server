using HQSCare.Application.Features.Orchards.DTOs;

namespace HQSCare.Api.Controllers;

public sealed record ConfigureBoundaryRequest(
    GeoJsonPolygonDto Boundary,
    string RowVersion);

public sealed record CreateZoneRequest(
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon);

public sealed record UpdateZoneRequest(
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon,
    string RowVersion);

public sealed record RelocateOrchardRequest(
    PositionCoordinatesDto TargetCenter,
    string BoundaryRowVersion);

public sealed record CreateOrchardLayoutVersionRequest(
    string VersionName,
    string? Notes = null,
    Guid? CropSeasonId = null);

public sealed record UpdateOrchardLayoutVersionRequest(
    string VersionName,
    string? Notes = null);
