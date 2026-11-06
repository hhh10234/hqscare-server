namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchRowDto(
    Guid Id,
    Guid ZoneId,
    string ZoneCode,
    string RowCode,
    string RowName,
    GeoJsonLineStringDto Line);

