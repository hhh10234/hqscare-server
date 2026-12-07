using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PhiAdjustmentDecisionReader(ApplicationDbContext context, PhiScheduleEvidence evidence)
{
    public async Task<IReadOnlyDictionary<Guid, PhiDecisionDto>> ReadAsync(Guid[] adjustmentIds, CancellationToken ct)
    {
        if (adjustmentIds.Length == 0)
        {
            return new Dictionary<Guid, PhiDecisionDto>();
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

        var decisions = new Dictionary<Guid, PhiDecisionDto>(rows.Count);
        foreach (var group in rows.GroupBy(row => (row.Season.Id, row.CareAction?.Id)))
        {
            var first = group.First();
            var action = first.CareAction;
            var pending = group.Where(row => row.Status == CarePlanAdjustmentStatus.Pending
                && row.Stage?.Status == CropSeasonStageStatus.Active && row.Expected is not null).ToArray();
            var basis = action is not null && PhiScheduleRules.RequiresReview(action)
                ? await evidence.ReadAsync(first.Season, action, pending.Select(row => PhiScheduleRules.ProposedDate(
                    row.Stage!, row.Expected!, row.NewCycleIntervalDays, row.NewOneTimeDate, row.VerifiedAt?.ToVietnamDate())), ct)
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
                    error = PhiScheduleRules.AssessChange(action, row.Stage, row.Expected, row.NewCycleIntervalDays,
                        row.NewOneTimeDate, row.VerifiedAt?.ToVietnamDate(), basis);
                }

                decisions.Add(row.Id, PhiDecisionDto.From(error, row.Season.Status == CropSeasonStatus.Active
                    && row.Stage?.Status == CropSeasonStageStatus.Active && row.Status == CarePlanAdjustmentStatus.Pending
                    && row.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
            }
        }

        return decisions;
    }
}
