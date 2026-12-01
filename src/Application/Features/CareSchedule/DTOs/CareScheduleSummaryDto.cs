namespace HQSCare.Application.Features.CareSchedule.DTOs;

public sealed record CareScheduleSummaryDto
{
    public int TotalItems { get; init; }
    public int OverdueCount { get; init; }
    public int DueCount { get; init; }
    public int WaitingVerificationCount { get; init; }
    public int CompletedVerifiedCount { get; init; }
    public int PlannedCount { get; init; }
}
