using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantOpenTaskDto(
    Guid Id,
    CareTaskType TaskType,
    CareTaskTargetScope TargetScope,
    CareTaskStatus Status,
    DateOnly ExecutionDate);

