using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapSearchPlantDto(
    Guid Id,
    Guid ZoneId,
    string ZoneCode,
    Guid RowId,
    string RowCode,
    Guid PositionId,
    int PositionCode,
    Guid VarietyId,
    string VarietyCode,
    string VarietyName,
    PlantLifecycleStatus LifecycleStatus,
    DateOnly PlantingDate,
    DateOnly StatusEffectiveDate,
    GeoJsonPointDto Location);

