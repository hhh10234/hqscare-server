namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CancelCareTaskRequestDto
{
    public string CancellationReason { get; init; } = string.Empty;
    public string RowVersion { get; init; } = string.Empty;
}
