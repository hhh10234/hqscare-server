using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapPlantDto(
    Guid Id,
    Guid VarietyId,
    string VarietyName,
    PlantLifecycleStatus LifecycleStatus,
    DateOnly PlantingDate);

