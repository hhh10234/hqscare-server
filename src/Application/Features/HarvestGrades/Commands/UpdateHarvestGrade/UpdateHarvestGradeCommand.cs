using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.HarvestGrades.Commands.UpdateHarvestGrade;

public sealed record UpdateHarvestGradeCommand(
    Guid OrchardId,
    Guid VarietyId,
    Guid GradeId,
    string? GradeName,
    int? GradeOrder,
    string? Description,
    byte[]? RowVersion) : ICommand;
