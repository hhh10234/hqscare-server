using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal static class PendingCareTaskReadScope
{
    public static IQueryable<CareTask> PlanGeneratedPendingTasks(this IQueryable<CareTask> tasks) =>
        tasks.Where(t => t.IsPlanGenerated && t.Status == CareTaskStatus.PendingScheduling);

    // Match an actual change to the schedule, not approval of an unrelated exception.
    // A tie between applied receipts is ambiguous, so neither can reopen an obligation.
    public static IQueryable<CarePlanAdjustment> CurrentApprovedReschedules(this IQueryable<CarePlanAdjustment> adjustments)
    {
        var applied = adjustments.Where(a => a.Status == CarePlanAdjustmentStatus.Applied
            && a.AppliedAt != null && (a.NewOneTimeDate != null || a.NewCycleIntervalDays != null));

        return applied.Where(a => a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException
            && a.ReviewedAt != null && a.ReviewedByUserId != null
            && a.AppliedExpectedDate != null
            && (a.NewOneTimeDate == a.AppliedExpectedDate || a.NewCycleIntervalDays > 0)
            && !applied.Any(other => other.SeasonalCarePlanId == a.SeasonalCarePlanId
                && other.TargetCropSeasonStageId == a.TargetCropSeasonStageId
                && other.CareActionId == a.CareActionId && other.Id != a.Id
                && other.AppliedAt >= a.AppliedAt));
    }
}
