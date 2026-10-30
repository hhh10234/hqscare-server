using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record ChangePlantStatusRequest(
    PlantLifecycleStatus? NewStatus,
    DateOnly? EffectiveDate,
    string? Reason,
    IReadOnlyList<Guid>? ConfirmedOpenTaskIds = null);
