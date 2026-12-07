using System.Globalization;
using System.Text.Json;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Services;

public readonly record struct ProtocolDeviationEvaluation(
    CarePlanDeviationClassification Classification,
    CarePlanAdjustmentApprovalStatus ApprovalStatus,
    string BaselineRuleSnapshotJson);

public static class ProtocolDeviationEvaluator
{
    public static ProtocolDeviationEvaluation Evaluate(
        CareAction careAction,
        ExpectedCare expectedCare,
        int? newCycleIntervalDays,
        DateOnly? newOneTimeDate)
    {
        ArgumentNullException.ThrowIfNull(careAction);
        ArgumentNullException.ThrowIfNull(expectedCare);

        var snapshotJson = JsonSerializer.Serialize(new
        {
            careActionId = careAction.Id,
            careType = careAction.CareType,
            enforcementLevel = careAction.EnforcementLevel.ToString(),
            recurrence = careAction.Recurrence.ToString(),
            baselineCycleIntervalDays = careAction.CycleIntervalDays,
            baselineMilestone = careAction.Milestone,
            allowedToleranceDays = careAction.AllowedToleranceDays,
            expectedDate = expectedCare.ExpectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            dueWindowStart = expectedCare.DueWindowStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            dueWindowEnd = expectedCare.DueWindowEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            vietGapCriterionCode = careAction.VietGapCriterionCode,
            preHarvestCutoffDays = careAction.PreHarvestCutoffDays
        });

        if (careAction.EnforcementLevel == CareEnforcementLevel.Advisory)
        {
            return new ProtocolDeviationEvaluation(
                CarePlanDeviationClassification.WithinTolerance,
                CarePlanAdjustmentApprovalStatus.AutoApproved,
                snapshotJson);
        }

        var tolerance = Math.Max(0, careAction.AllowedToleranceDays);
        int deltaDays = 0;

        if (careAction.Recurrence == CareActionRecurrence.Recurring && newCycleIntervalDays.HasValue && careAction.CycleIntervalDays.HasValue)
        {
            deltaDays = Math.Abs(newCycleIntervalDays.Value - careAction.CycleIntervalDays.Value);
        }
        else if (careAction.Recurrence == CareActionRecurrence.OneTime && newOneTimeDate.HasValue)
        {
            deltaDays = Math.Abs(newOneTimeDate.Value.DayNumber - expectedCare.ExpectedDate.DayNumber);
        }

        if (deltaDays <= tolerance)
        {
            return new ProtocolDeviationEvaluation(
                CarePlanDeviationClassification.WithinTolerance,
                CarePlanAdjustmentApprovalStatus.AutoApproved,
                snapshotJson);
        }

        if (careAction.EnforcementLevel == CareEnforcementLevel.Recommended)
        {
            return new ProtocolDeviationEvaluation(
                CarePlanDeviationClassification.MinorDeviation,
                CarePlanAdjustmentApprovalStatus.AutoApproved,
                snapshotJson);
        }

        return new ProtocolDeviationEvaluation(
            CarePlanDeviationClassification.MajorExceptionRequired,
            CarePlanAdjustmentApprovalStatus.PendingExceptionReview,
            snapshotJson);
    }
}
