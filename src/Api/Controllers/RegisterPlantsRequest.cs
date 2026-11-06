using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record RegisterPlantsRequest(
    RegisterPlantsRegistrationMode Mode,
    Guid VarietyId,
    IReadOnlyList<Guid>? PositionIds = null,
    Guid? ZoneId = null,
    Guid? RowId = null,
    DateOnly? PlantingDate = null,
    PlantLifecycleStatus? InitialStatus = null,
    DateOnly? StatusEffectiveDate = null,
    string? StatusReason = null,
    string? Notes = null,
    bool ConfirmRemaining = false,
    string? ConfirmationSnapshotToken = null);
