namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchPositionDto(
    Guid Id,
    Guid ZoneId,
    string ZoneCode,
    Guid RowId,
    string RowCode,
    int PositionCode,
    GeoJsonPointDto Location,
    MapPlantDto? CurrentPlant);

