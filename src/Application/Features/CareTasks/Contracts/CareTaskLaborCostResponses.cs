using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Contracts;

public sealed record TaskLaborCostResponse(
    Guid TaskId,
    CareTaskType TaskType,
    CareTaskStatus Status,
    CareTaskExecutionMethod? ExecutionMethod,
    DateOnly? ExecutionDate,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VerifiedAt,
    IReadOnlyList<TaskLaborCostWorkerResponse> Workers,
    decimal? TotalLaborCost,
    string? LaborCostNote,
    byte[] RowVersion);

public sealed record TaskLaborCostWorkerResponse(
    Guid WorkerId,
    string Name,
    DateTimeOffset JoinedAt,
    DateTimeOffset? CompletedAt);
