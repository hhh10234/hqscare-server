namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record UpdateCareTaskNotesRequestDto
{
    public string? Notes { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}
