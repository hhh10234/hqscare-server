using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantStatusHistoryItemDto(
    PlantLifecycleStatus Status,
    DateOnly EffectiveDate,
    string? Reason);

