using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantPositionHistoryItemDto(
    Guid PlantId,
    Guid VarietyId,
    string VarietyCode,
    string VarietyName,
    DateOnly PlantingDate,
    PlantLifecycleStatus LifecycleStatus,
    DateOnly StatusEffectiveDate,
    string? StatusReason,
    Guid? ReplacesPlantId);

