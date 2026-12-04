namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchPositionDto(
    Guid Id,
    Guid ZoneId,
    string ZoneName,
    Guid RowId,
    string RowName,
    int PositionCode,
    GeoJsonPointDto Location,
    MapPlantDto? CurrentPlant);

