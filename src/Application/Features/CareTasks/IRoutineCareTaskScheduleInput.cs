using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks;

public interface IRoutineCareTaskScheduleInput
{
    CareTaskTargetScope TargetScope { get; }
    CareTaskExecutionMethod ExecutionMethod { get; }
    DateOnly ExecutionDate { get; }
    Guid? TargetZoneId { get; }
    Guid? TargetRowId { get; }
    Guid? TargetPlantId { get; }
    IReadOnlyList<Guid>? SpecificPlantIds { get; }
    string? WorkInstructions { get; }
    string? Notes { get; }
    IReadOnlyList<PlannedResourceInputDto>? PlannedResources { get; }
}
