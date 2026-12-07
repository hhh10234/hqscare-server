using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;

public sealed record CreateRoutineCareTaskCommand(
    CareTaskTargetScope TargetScope,
    Guid? TargetZoneId,
    Guid? TargetRowId,
    Guid? TargetPlantId,
    IReadOnlyList<Guid>? SpecificPlantIds,
    DateOnly ExecutionDate,
    CareTaskExecutionMethod ExecutionMethod,
    Guid CropSeasonId,
    Guid CropSeasonStageId,
    Guid? ExpectedCareId,
    string? WorkInstructions,
    string? Notes,
    IReadOnlyList<PlannedResourceInputDto>? PlannedResources
) : ICommand<Result<CreateCareTaskResponseDto>>, IRoutineCareTaskScheduleInput;
