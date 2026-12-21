using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Inspections.Commands.CreateInspection;

public sealed record CreateInspectionCommand(
    Guid OrchardId,
    DateOnly? InspectionDate,
    string? Scope,
    Guid? TargetZoneId,
    Guid? TargetRowId,
    Guid? TargetPlantId,
    Guid? PlannedCareActionId,
    string? Result,
    string? Notes) : ICommand<Result<InspectionDetailResponse>>
{
    public Guid? ExistingInspectionId { get; init; }
    public string? Reason { get; init; }
    public string? RowVersion { get; init; }
}
