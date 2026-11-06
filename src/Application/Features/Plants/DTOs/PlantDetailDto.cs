using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantDetailDto(
    Guid Id,
    byte[] RowVersion,
    PlantLocationDto Location,
    Guid VarietyId,
    string VarietyCode,
    string VarietyName,
    DateOnly PlantingDate,
    PlantLifecycleStatus LifecycleStatus,
    bool IsEnded,
    DateOnly StatusEffectiveDate,
    string? StatusReason,
    string? Notes,
    Guid? ReplacesPlantId,
    IReadOnlyList<PlantStatusHistoryItemDto> StatusHistory,
    IReadOnlyList<PlantPositionHistoryItemDto> PositionHistory,
    int PositionHistoryCount,
    PlantLinkedHistoryDto LinkedHistory);

