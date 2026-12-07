using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Commands.ScheduleCareTask;

public sealed record ScheduleCareTaskCommand(
    Guid Id,
    string? RowVersion,
    DateOnly ExecutionDate,
    CareTaskTargetScope TargetScope,
    CareTaskExecutionMethod ExecutionMethod,
    Guid? TargetZoneId,
    Guid? TargetRowId,
    Guid? TargetPlantId,
    IReadOnlyList<Guid>? SpecificPlantIds,
    string? WorkInstructions,
    string? Notes,
    IReadOnlyList<PlannedResourceInputDto>? PlannedResources)
    : ICommand<Result<CreateCareTaskResponseDto>>, IRoutineCareTaskScheduleInput;
