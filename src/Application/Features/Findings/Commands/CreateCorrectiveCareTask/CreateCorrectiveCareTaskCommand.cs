using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Findings.Commands.CreateCorrectiveCareTask;

public sealed record CreateCorrectiveCareTaskCommand(
    Guid OrchardId,
    Guid FindingId,
    DateOnly? ExecutionDate,
    string? ChosenTreatment,
    string? WorkInstructions,
    string? Notes,
    string? FindingRowVersion,
    IReadOnlyList<CorrectivePlannedResourceInput?>? PlannedResources) : ICommand<Result<CareTaskCreatedResponse>>;
