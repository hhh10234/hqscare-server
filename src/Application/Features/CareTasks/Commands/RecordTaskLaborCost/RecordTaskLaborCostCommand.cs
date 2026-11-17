using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;

public sealed record RecordTaskLaborCostCommand(
    Guid OrchardId,
    Guid TaskId,
    decimal? TotalLaborCost,
    string? LaborCostNote,
    string? CorrectionReason,
    byte[] RowVersion) : ICommand;
