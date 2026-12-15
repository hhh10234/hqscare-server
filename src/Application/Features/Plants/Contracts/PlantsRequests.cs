using HQSCare.Application.Features.Plants.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Contracts;

public sealed record ChangePlantStatusRequest(
    PlantLifecycleStatus? NewStatus,
    DateOnly? EffectiveDate,
    string? Reason,
    string? ConfirmedOpenTasksVersion = null,
    string? RowVersion = null);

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

public sealed record ReplacePlantRequest(
    Guid? CurrentPlantId,
    Guid VarietyId,
    DateOnly? PlantingDate,
    string? Reason = null,
    string? ConfirmedOpenTasksVersion = null,
    string? RowVersion = null);

public sealed record UpdatePlantInformationRequest(Guid? VarietyId, DateOnly? PlantingDate, string? Notes, string? RowVersion);
