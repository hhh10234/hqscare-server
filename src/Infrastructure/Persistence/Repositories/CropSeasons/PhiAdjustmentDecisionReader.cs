using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;
using HQSCare.Application.Features.CropSeasons.Common;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PhiAdjustmentDecisionReader(ApplicationDbContext context, PhiScheduleEvidence evidence)
{
    public async Task<IReadOnlyDictionary<Guid, PhiDecisionResponse>> ReadAsync(Guid[] adjustmentIds, CancellationToken ct)
    {
        if (adjustmentIds.Length == 0)
        {
            return new Dictionary<Guid, PhiDecisionResponse>();
        }

        var rows = await (
            from adjustment in context.CarePlanAdjustments.AsNoTracking()
            where adjustmentIds.Contains(adjustment.Id) && adjustment.SeasonalCarePlan!.CropSeason != null
            join expected in context.ExpectedCares.AsNoTracking()
                on new { StageId = adjustment.TargetCropSeasonStageId, adjustment.CareActionId }
                equals new { StageId = expected.CropSeasonStageId, expected.CareActionId } into matches
            from expected in matches.DefaultIfEmpty()
            select new
            {
                adjustment.Id, adjustment.Status, adjustment.ApprovalStatus, adjustment.ErrorMessage,
                adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate,
                Season = adjustment.SeasonalCarePlan!.CropSeason!, adjustment.CareAction,
                Expected = expected, Stage = expected == null ? null : expected.CropSeasonStage,
                VerifiedAt = expected == null ? null : context.CareTasks
                    .Where(task => task.ExpectedCareId == expected.Id && task.Status == CareTaskStatus.Verified)
                    .Max(task => task.VerifiedAt)
            }).ToListAsync(ct);

        var decisions = new Dictionary<Guid, PhiDecisionResponse>(rows.Count);
        foreach (var group in rows.GroupBy(row => (row.Season.Id, row.CareAction?.Id)))
        {
            var first = group.First();
            var action = first.CareAction;
            var pending = group.Where(row => row.Status == CarePlanAdjustmentStatus.Pending
                && row.Stage?.Status == CropSeasonStageStatus.Active && row.Expected is not null).ToArray();
            var basis = action is not null && PhiScheduleRules.RequiresReview(action)
                ? await evidence.ReadAsync(first.Season, action, pending.Select(row => PhiScheduleRules.ProposedDate(
                    row.Stage!, row.Expected!, row.NewCycleIntervalDays, row.NewOneTimeDate, row.VerifiedAt?.ToVietnamDate())).OfType<DateOnly>(), ct)
                : null;

            foreach (var row in group)
            {
                var error = Error.None;
                if (row.ErrorMessage == CropSeasonErrors.PhiShorteningForbidden.Code)
                {
                    error = CropSeasonErrors.PhiShorteningForbidden;
                }
                else if (row.ErrorMessage == CropSeasonErrors.PhiEvidenceInsufficient.Code)
                {
                    error = CropSeasonErrors.PhiEvidenceInsufficient;
                }
                else if (row.Status == CarePlanAdjustmentStatus.Pending && row.Stage?.Status == CropSeasonStageStatus.Active
                    && row.Expected is not null && action is not null)
                {
                    var anchor = row.VerifiedAt?.ToVietnamDate();
                    error = PhiScheduleRules.HasRepresentableSchedule(action, row.Stage, row.Expected, row.NewCycleIntervalDays,
                        row.NewOneTimeDate, anchor)
                        ? PhiScheduleRules.AssessChange(action, row.Stage, row.Expected, row.NewCycleIntervalDays, row.NewOneTimeDate, anchor, basis)
                        : CropSeasonErrors.CarePlanOccurrenceDateOutOfRange;
                }

                var canApprove = row.Season.Status == CropSeasonStatus.Active
                    && row.Stage?.Status == CropSeasonStageStatus.Active && row.Status == CarePlanAdjustmentStatus.Pending
                    && row.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview;
                decisions.Add(row.Id, error == CropSeasonErrors.CarePlanOccurrenceDateOutOfRange
                    ? new PhiDecisionResponse(false, false, [])
                    : PhiDecisionResponse.From(error, canApprove));
            }
        }

        return decisions;
    }
}
