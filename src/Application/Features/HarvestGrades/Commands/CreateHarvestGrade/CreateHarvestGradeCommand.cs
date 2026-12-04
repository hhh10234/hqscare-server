using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.HarvestGrades.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestGrades.Commands.CreateHarvestGrade;

public sealed record CreateHarvestGradeCommand(
    Guid OrchardId,
    Guid VarietyId,
    string? GradeName,
    int? GradeOrder,
    string? Description) : ICommand<Result<CreateHarvestGradeResponseDto>>;
