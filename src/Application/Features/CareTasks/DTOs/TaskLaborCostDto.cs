using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record TaskLaborCostDto(
    Guid TaskId,
    CareTaskType TaskType,
    CareTaskStatus Status,
    CareTaskExecutionMethod? ExecutionMethod,
    DateOnly? ExecutionDate,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VerifiedAt,
    IReadOnlyList<TaskLaborCostWorkerDto> Workers,
    decimal? TotalLaborCost,
    string? LaborCostNote,
    byte[] RowVersion);

public sealed record TaskLaborCostWorkerDto(
    Guid WorkerId,
    string Name,
    DateTimeOffset JoinedAt,
    DateTimeOffset? CompletedAt);
