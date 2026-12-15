using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Findings.Commands.CreateFinding;

public sealed record CreateFindingCommand(
    Guid OrchardId,
    DateOnly? RecordedDate,
    string? AffectedScope,
    Guid? AffectedZoneId,
    Guid? AffectedRowId,
    Guid? AffectedPlantId,
    Guid? InspectionResultId,
    string? Description,
    string? Notes) : ICommand<Result<FindingDetailResponse>>;
