namespace HQSCare.Application.Features.Findings.Contracts;

public sealed record CorrectFindingRequest(string Description, string? Notes, string RowVersion, string Reason);

public sealed record CancelFindingRequest(string RowVersion, string Reason);
