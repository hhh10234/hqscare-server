namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchRowDto(
    Guid Id,
    Guid ZoneId,
    string ZoneName,
    string RowName,
    GeoJsonLineStringDto Line);

