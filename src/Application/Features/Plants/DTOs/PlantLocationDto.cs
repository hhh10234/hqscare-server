using HQSCare.Application.Features.OrchardMap.DTOs;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantLocationDto(
    Guid PositionId,
    int PositionCode,
    Guid RowId,
    string RowName,
    Guid ZoneId,
    string ZoneName,
    GeoJsonPointDto Location);

