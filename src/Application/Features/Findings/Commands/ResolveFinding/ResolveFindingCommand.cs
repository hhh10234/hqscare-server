using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Findings.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Findings.Commands.ResolveFinding;

public sealed record ResolveFindingCommand(
    Guid OrchardId,
    Guid FindingId,
    DateOnly? ResolvedDate,
    string? ConcludingObservation,
    string? RowVersion) : ICommand<Result<FindingDetailDto>>;
