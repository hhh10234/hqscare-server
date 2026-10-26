using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;

public sealed record ChangePlantStatusCommand(
    Guid PlantId,
    PlantLifecycleStatus? Status,
    DateOnly? EffectiveDate,
    string? Reason,
    bool ConfirmOpenTasks) : ICommand;
