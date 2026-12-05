namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record ZoneNameOptionDto(
    Guid Id,
    Guid OrchardId,
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon,
    string RowVersion);
