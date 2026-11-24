using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestGrades.DTOs;

public sealed record HarvestGradeDto(
    Guid Id,
    Guid VarietyId,
    string GradeName,
    int GradeOrder,
    string? Description,
    HarvestGradeStatus Status,
    bool IsUsed,
    byte[] RowVersion);
