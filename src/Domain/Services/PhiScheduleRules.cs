using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Services;

public sealed record PhiScheduleBasis(DateOnly? EarliestPlannedHarvest, IReadOnlyDictionary<DateOnly, int> VerifiedCutoffDays);

public static class PhiScheduleRules
{
    public static bool RequiresReview(CareAction action) => action.DefaultInputProductId.HasValue
        || action.PreHarvestCutoffDays.HasValue || action.ProtocolProductBasis is not null;

    public static DateOnly ProposedDate(CropSeasonStage stage, ExpectedCare care, int? cycleDays, DateOnly? oneTimeDate, DateOnly? anchor)
        => oneTimeDate ?? (cycleDays.HasValue ? anchor?.AddDays(cycleDays.Value) ?? stage.StartDate ?? care.ExpectedDate : care.ExpectedDate);

    public static Error AssessChange(
        CareAction action, CropSeasonStage stage, ExpectedCare care, int? cycleDays, DateOnly? oneTimeDate,
        DateOnly? anchor, PhiScheduleBasis? basis)
    {
        if (!RequiresReview(action) || (!cycleDays.HasValue && !oneTimeDate.HasValue))
        {
            return Error.None;
        }

        var proposed = ProposedDate(stage, care, cycleDays, oneTimeDate, anchor);
        return AssessExecution(action, care.ExpectedDate, proposed, basis, recurringChange: cycleDays.HasValue);
    }

    public static Error AssessExecution(
        CareAction action, DateOnly original, DateOnly proposed, PhiScheduleBasis? basis, bool recurringChange)
    {
        var minimum = Math.Max(action.PreHarvestCutoffDays ?? 0, action.ProtocolProductPhiDays ?? 0);
        if (basis?.EarliestPlannedHarvest is { } harvest && minimum > 0 && harvest.DayNumber - proposed.DayNumber < minimum)
        {
            return CropSeasonErrors.PhiShorteningForbidden;
        }

        int? cutoff = null;
        if (basis is not null && basis.VerifiedCutoffDays.TryGetValue(proposed, out var verifiedDays))
        {
            cutoff = Math.Max(verifiedDays, minimum);
        }

        return Assess(RequiresReview(action), original, proposed, basis?.EarliestPlannedHarvest, cutoff, recurringChange);
    }

    public static Error Assess(bool requiresReview, DateOnly original, DateOnly proposed,
        DateOnly? plannedHarvest, int? cutoffDays, bool recurringChange = false)
    {
        if (!requiresReview)
        {
            return Error.None;
        }

        if (plannedHarvest.HasValue && cutoffDays.HasValue)
        {
            return plannedHarvest.Value.DayNumber - proposed.DayNumber >= cutoffDays.Value
                ? Error.None
                : CropSeasonErrors.PhiShorteningForbidden;
        }

        return !recurringChange && proposed <= original ? Error.None : CropSeasonErrors.PhiEvidenceInsufficient;
    }

    public static bool IsDenial(Error error) => error == CropSeasonErrors.PhiShorteningForbidden
        || error == CropSeasonErrors.PhiEvidenceInsufficient;
}
