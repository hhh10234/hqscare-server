using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record ChangePlantStatusRequest(
    PlantLifecycleStatus? NewStatus,
    DateOnly? EffectiveDate,
    string? Reason,
    string? ConfirmedOpenTasksVersion = null,
    string? RowVersion = null);
