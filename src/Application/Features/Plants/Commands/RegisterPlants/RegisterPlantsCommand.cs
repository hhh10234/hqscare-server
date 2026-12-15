using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Plants.Common;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Commands.RegisterPlants;

public sealed record RegisterPlantsCommand(
    Guid OrchardId,
    RegisterPlantsRegistrationMode Mode,
    IReadOnlyList<Guid>? PositionIds,
    Guid? ZoneId,
    Guid? RowId,
    Guid VarietyId,
    DateOnly? PlantingDate,
    PlantLifecycleStatus? InitialStatus = null,
    DateOnly? StatusEffectiveDate = null,
    string? StatusReason = null,
    string? Notes = null,
    bool ConfirmRemaining = false,
    string? ConfirmationSnapshotToken = null) : ICommand<Result<RegisterPlantsResponse>>, ISpatialCommand;
