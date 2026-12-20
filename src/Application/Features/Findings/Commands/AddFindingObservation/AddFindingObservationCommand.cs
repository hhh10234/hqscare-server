using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Findings.Commands.AddFindingObservation;

public sealed record AddFindingObservationCommand(
    Guid OrchardId,
    Guid FindingId,
    DateOnly? ObservationDate,
    string? Observation,
    string? RowVersion) : ICommand<Result<FindingObservationResponse>>;
