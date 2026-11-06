using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantInspectionHistoryItemDto(
    Guid Id,
    DateOnly InspectionDate,
    InspectionOutcome Result,
    string? Notes);

