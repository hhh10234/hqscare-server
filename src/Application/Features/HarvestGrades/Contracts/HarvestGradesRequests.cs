namespace HQSCare.Application.Features.HarvestGrades.Contracts;

public sealed record CreateHarvestGradeRequest(string? GradeName, int? GradeOrder, string? Description);

public sealed record UpdateHarvestGradeRequest(string? GradeName, int? GradeOrder, string? Description, byte[]? RowVersion);

public sealed record RetireHarvestGradeRequest(byte[]? RowVersion);
