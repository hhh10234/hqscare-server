using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record UpdateCareTaskDetailsRequestDto
{
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public CareTaskExecutionMethod ExecutionMethod { get; init; }
    public IReadOnlyList<PlannedResourceInputDto>? PlannedResources { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}
