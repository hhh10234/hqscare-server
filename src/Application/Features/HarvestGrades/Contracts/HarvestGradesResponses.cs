using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestGrades.Contracts;

public sealed record CreateHarvestGradeResponse(Guid Id);

public sealed record HarvestGradeResponse(
    Guid Id,
    Guid VarietyId,
    string GradeName,
    int GradeOrder,
    string? Description,
    HarvestGradeStatus Status,
    bool IsUsed,
    byte[] RowVersion);
