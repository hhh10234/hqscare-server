namespace HQSCare.Application.Features.CareTasks.Contracts;

public sealed record CareTaskProgressUpdateResponse(
    Guid Id,
    string? WorkerName,
    string Note,
    string IssueFlag,
    DateTimeOffset UpdateTime);
