using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record ExecutedCareTaskDto(
    Guid TaskId,
    CareTaskType TaskType,
    CareTaskStatus Status,
    CareTaskExecutionMethod ExecutionMethod,
    CareTaskTargetScope TargetScope,
    DateOnly ExecutionDate,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VerifiedAt,
    Guid? CropSeasonId,
    string? CropSeasonName,
    Guid ZoneId,
    string ZoneCode,
    string ZoneName,
    Guid? RowId,
    string? RowCode,
    string? RowName,
    Guid? PlantId,
    int? PlantPositionCode,
    int? TargetPlantCount,
    int WorkerCount,
    decimal? TotalLaborCost);
