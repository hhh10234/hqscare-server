using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CreateRoutineCareTaskRequestDto
{
    public CareTaskTargetScope TargetScope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public IReadOnlyList<Guid>? SpecificPlantIds { get; init; }
    public DateOnly ExecutionDate { get; init; }
    public CareTaskExecutionMethod ExecutionMethod { get; init; }
    public Guid CropSeasonId { get; init; }
    public Guid CropSeasonStageId { get; init; }
    public Guid? ExpectedCareId { get; init; }
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public IReadOnlyList<PlannedResourceInputDto>? PlannedResources { get; init; }
}
