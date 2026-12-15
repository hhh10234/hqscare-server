using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.CareTasks.Contracts;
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
    IReadOnlyList<PlannedResourceInput>? PlannedResources
) : ICommand<Result<CreateCareTaskResponse>>, IRoutineCareTaskScheduleInput;
