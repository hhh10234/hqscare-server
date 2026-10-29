using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Plants.Commands.ReplacePlant;

public sealed record ReplacePlantCommand(
    Guid PlantPositionId,
    Guid VarietyId,
    DateOnly? PlantingDate,
    string? Reason,
    bool ConfirmOpenTasks) : ICommand<Result<ReplacePlantResponseDto>>;

