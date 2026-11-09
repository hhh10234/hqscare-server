using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;

public sealed record ChangePlantStatusCommand(
    Guid Id,
    PlantLifecycleStatus? NewStatus,
    DateOnly? EffectiveDate,
    string? Reason,
    string? ConfirmedOpenTasksVersion,
    string? RowVersion) : ICommand;

