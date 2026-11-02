using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantTaskHistoryItemDto(
    Guid Id,
    CareTaskType TaskType,
    CareTaskTargetScope TargetScope,
    CareTaskStatus Status,
    DateOnly ExecutionDate,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VerifiedAt,
    string? CareType,
    Guid? FindingId);

