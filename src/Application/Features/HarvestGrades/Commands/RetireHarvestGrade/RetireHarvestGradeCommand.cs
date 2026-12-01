using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.HarvestGrades.Commands.RetireHarvestGrade;

public sealed record RetireHarvestGradeCommand(Guid OrchardId, Guid VarietyId, Guid GradeId, byte[]? RowVersion) : ICommand;
