using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchPlantDto(
    Guid Id,
    Guid ZoneId,
    string ZoneName,
    Guid RowId,
    string RowName,
    Guid PositionId,
    int PositionCode,
    Guid VarietyId,
    string VarietyName,
    PlantLifecycleStatus LifecycleStatus,
    DateOnly PlantingDate,
    DateOnly StatusEffectiveDate,
    GeoJsonPointDto Location);

