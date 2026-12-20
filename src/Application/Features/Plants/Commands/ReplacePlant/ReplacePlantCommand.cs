using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Plants.Commands.ReplacePlant;

public sealed record ReplacePlantCommand(
    Guid PlantPositionId,
    Guid? CurrentPlantId,
    Guid VarietyId,
    DateOnly? PlantingDate,
    string? Reason,
    string? ConfirmedOpenTasksVersion,
    string? RowVersion) : ICommand<Result<ReplacePlantResponse>>;
