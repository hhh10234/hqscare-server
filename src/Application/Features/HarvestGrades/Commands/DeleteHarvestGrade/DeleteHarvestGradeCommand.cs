using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.HarvestGrades.Commands.DeleteHarvestGrade;

// RowVersion is the base64 text from the query string because DELETE has no body (same contract as InputProducts_Delete).
public sealed record DeleteHarvestGradeCommand(Guid OrchardId, Guid VarietyId, Guid GradeId, string? RowVersion) : ICommand;
