using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Common;

public static class PlantStatusHistory
{
    // A plant changes status at most once (Active -> terminal), so its own row holds its whole status history; seeded plants
    // have no ChangeHistory rows, so the audit table cannot be the source (SPEC section 14).
    public static IReadOnlyList<PlantStatusHistoryItemResponse> Build(
        PlantLifecycleStatus lifecycleStatus,
        DateOnly plantingDate,
        DateOnly statusEffectiveDate,
        string? statusReason)
    {
        var active = new PlantStatusHistoryItemResponse(PlantLifecycleStatus.Active, plantingDate, null);

        return lifecycleStatus == PlantLifecycleStatus.Active
            ? [active]
            : [new PlantStatusHistoryItemResponse(lifecycleStatus, statusEffectiveDate, statusReason), active];
    }
}
