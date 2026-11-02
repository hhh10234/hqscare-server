using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantFindingHistoryItemDto(
    Guid Id,
    DateOnly RecordedDate,
    FindingStatus Status,
    string Description,
    DateOnly? ResolvedDate,
    Guid? InspectionResultId);

