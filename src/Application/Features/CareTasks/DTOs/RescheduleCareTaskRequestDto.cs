namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record RescheduleCareTaskRequestDto
{
    public DateOnly NewExecutionDate { get; init; }
    public string? Reason { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}
