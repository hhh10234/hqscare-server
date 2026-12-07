using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SeasonalCarePlanQueries(ApplicationDbContext context, PhiAdjustmentDecisionReader phiDecisions)
    : ISeasonalCarePlanQueries
{
    public async Task<Result<SeasonalCarePlanDetailDto>> GetOverviewAsync(
        Guid cropSeasonId,
        Guid ownerId,
        DateOnly todayVn,
        int maxExpectedCares = ISeasonalCarePlanQueries.OverviewExpectedCaresHardLimit,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var seasonHeader = await context.CropSeasons
            .AsNoTracking()
            .Where(s => s.Id == cropSeasonId && s.Zone!.MemberOrchard!.OwnerId == ownerId)
            .Select(s => new
            {
                s.Id,
                s.SeasonName,
                SeasonStatus = s.Status.ToString(),
                SeasonStatusEnum = s.Status,
                MemberOrchardId = s.Zone!.MemberOrchardId,
                s.RowVersion,
                HasCarePlan = s.CarePlan != null,
                CarePlanId = s.CarePlan != null ? s.CarePlan.Id : (Guid?)null,
                VarietyLifecycleId = s.CarePlan != null ? s.CarePlan.VarietyLifecycleId : Guid.Empty,
                ProtocolAdoptionId = s.CarePlan != null ? s.CarePlan.ProtocolAdoptionId : null,
                AppliedLifecycleVersion = s.CarePlan != null ? s.CarePlan.AppliedLifecycleVersion : 0,
                CreatedDate = s.CarePlan != null ? s.CarePlan.CreatedDate : default,
                ActiveStage = s.Stages
                    .Where(st => st.Status == CropSeasonStageStatus.Active)
                    .Select(st => new SeasonalCarePlanActiveStageDto
                    {
                        StageId = st.Id,
                        StageName = st.StageName,
                        StartDate = st.StartDate,
                        ExpectedReviewDate = st.ExpectedReviewDate
                    })
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        if (seasonHeader is null)
        {
            return Result.Failure<SeasonalCarePlanDetailDto>(CropSeasonErrors.NotFound(cropSeasonId));
        }

        if (!seasonHeader.HasCarePlan || !seasonHeader.CarePlanId.HasValue)
        {
            return Result.Failure<SeasonalCarePlanDetailDto>(CropSeasonErrors.NoCarePlan);
        }

        IReadOnlyList<SeasonalCarePlanExpectedCareItemDto> expectedCares = [];
        if (seasonHeader.ActiveStage is not null)
        {
            var carePlanId = seasonHeader.CarePlanId.Value;
            var activeStageId = seasonHeader.ActiveStage.StageId;
            var memberOrchardId = seasonHeader.MemberOrchardId;
            var isSeasonActive = seasonHeader.SeasonStatusEnum == CropSeasonStatus.Active;
            var pendingTasks = context.CareTasks.PlanGeneratedPendingTasks();

            var rows = await context.ExpectedCares
                .AsNoTracking()
                .Where(ec => ec.CropSeasonStageId == activeStageId)
                .OrderBy(ec => ec.ExpectedDate)
                .ThenBy(ec => ec.Id)
                .Take(maxExpectedCares + 1)
                .Select(ec => new SeasonalCarePlanExpectedCareItemDto
                {
                    ExpectedCareId = ec.Id,
                    CareActionId = ec.CareActionId,
                    ActionName = ec.CareAction != null ? ec.CareAction.CareType : string.Empty,
                    ActionType = ec.CareAction != null ? ec.CareAction.Recurrence.ToString() : string.Empty,
                    ExpectedDate = ec.ExpectedDate,
                    PendingCareTaskId = isSeasonActive
                        && ec.EnforcementLevel == CareEnforcementLevel.Mandatory
                        && ec.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                        && ec.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                        && ec.CropSeasonStage != null
                        && ec.CropSeasonStage.Status == CropSeasonStageStatus.Active
                        && ec.CropSeasonStage.CropSeasonId == cropSeasonId
                            ? pendingTasks
                                .Where(t => t.ExpectedCareId == ec.Id
                                    && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                                    && t.CropSeasonStageId == activeStageId
                                    && t.CropSeasonId == cropSeasonId
                                    && t.MemberOrchardId == memberOrchardId)
                                .Select(t => (Guid?)t.Id)
                                .FirstOrDefault()
                            : null,
                    CycleIntervalDays = ec.CareAction != null && ec.CareAction.Recurrence == CareActionRecurrence.OneTime
                        ? null
                        : context.CarePlanAdjustments
                            .Where(a => a.SeasonalCarePlanId == carePlanId
                                     && a.TargetCropSeasonStageId == activeStageId
                                     && a.CareActionId == ec.CareActionId
                                     && a.Status == CarePlanAdjustmentStatus.Applied
                                     && a.NewCycleIntervalDays != null)
                            .OrderByDescending(a => a.EffectiveDate)
                            .ThenByDescending(a => a.Id)
                            .Select(a => a.NewCycleIntervalDays)
                            .FirstOrDefault()
                          ?? (ec.CareAction != null ? ec.CareAction.CycleIntervalDays : null),
                    IsOverdue = ec.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                                && ec.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                                && todayVn > ec.DueWindowEnd,
                    EnforcementLevel = ec.EnforcementLevel,
                    AssignedOwnerUserId = ec.AssignedOwnerUserId,
                    DueWindowStart = ec.DueWindowStart,
                    DueWindowEnd = ec.DueWindowEnd,
                    ComplianceStatus = ec.ComplianceStatus
                })
                .ToListAsync(ct);

            if (rows.Count > maxExpectedCares)
            {
                return Result.Failure<SeasonalCarePlanDetailDto>(CropSeasonErrors.CarePlanReadLimitExceeded);
            }

            expectedCares = rows;
        }

        return Result.Success(new SeasonalCarePlanDetailDto
        {
            CropSeasonId = seasonHeader.Id,
            SeasonName = seasonHeader.SeasonName,
            SeasonStatus = seasonHeader.SeasonStatus,
            VarietyLifecycleId = seasonHeader.VarietyLifecycleId,
            ProtocolAdoptionId = seasonHeader.ProtocolAdoptionId,
            AppliedLifecycleVersion = seasonHeader.AppliedLifecycleVersion,
            CreatedDate = seasonHeader.CreatedDate,
            ActiveStage = seasonHeader.ActiveStage,
            ExpectedCares = expectedCares,
            RowVersion = Convert.ToBase64String(seasonHeader.RowVersion)
        });
    }

    public async Task<Result<PagedAdjustmentsDto>> GetAdjustmentsHistoryAsync(
        Guid cropSeasonId,
        Guid ownerId,
        int limit,
        AdjustmentHistoryCursor? cursor,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var seasonScope = await context.CropSeasons
            .AsNoTracking()
            .Where(s => s.Id == cropSeasonId && s.Zone!.MemberOrchard!.OwnerId == ownerId)
            .Select(s => new
            {
                CarePlanId = s.CarePlan != null ? s.CarePlan.Id : (Guid?)null
            })
            .FirstOrDefaultAsync(ct);

        if (seasonScope is null)
        {
            return Result.Failure<PagedAdjustmentsDto>(CropSeasonErrors.NotFound(cropSeasonId));
        }

        if (!seasonScope.CarePlanId.HasValue)
        {
            return Result.Failure<PagedAdjustmentsDto>(CropSeasonErrors.NoCarePlan);
        }

        var carePlanId = seasonScope.CarePlanId.Value;
        var baseQuery = context.CarePlanAdjustments
            .AsNoTracking()
            .Where(a => a.SeasonalCarePlanId == carePlanId);

        if (cursor is not null)
        {
            var cursorDate = cursor.EffectiveDate;
            var cursorId = cursor.AdjustmentId;
            baseQuery = baseQuery.Where(a =>
                a.EffectiveDate < cursorDate ||
                (a.EffectiveDate == cursorDate && a.Id.CompareTo(cursorId) < 0));
        }

        var rows = await baseQuery
            .OrderByDescending(a => a.EffectiveDate)
            .ThenByDescending(a => a.Id)
            .Take(limit + 1)
            .Select(a => new CarePlanAdjustmentDto
            {
                AdjustmentId = a.Id,
                CareActionId = a.CareActionId,
                TargetStageId = a.TargetCropSeasonStageId,
                BaselineRuleSnapshot = a.BaselineRuleSnapshot,
                OriginalRule = a.OriginalRule,
                AdjustedRule = a.AdjustedRule,
                Reason = a.Reason,
                EffectiveDate = a.EffectiveDate,
                NewCycleIntervalDays = a.NewCycleIntervalDays,
                NewOneTimeDate = a.NewOneTimeDate,
                Status = a.Status.ToString(),
                DeviationClassification = a.DeviationClassification,
                ApprovalStatus = a.ApprovalStatus,
                AppliedAt = a.AppliedAt,
                AppliedExpectedDate = a.AppliedExpectedDate,
                AnchorVerifiedDate = a.AnchorVerifiedDate,
                ReviewerCredentialRef = a.ReviewerCredentialRef,
                ReviewedAt = a.ReviewedAt,
                ReviewDecisionNote = a.ReviewDecisionNote,
                CreatedAt = EF.Property<DateTimeOffset>(a, "CreatedAt")
            })
            .ToListAsync(ct);

        var hasMore = rows.Count > limit;
        var items = hasMore ? rows.Take(limit).ToList() : rows;
        var decisions = await phiDecisions.ReadAsync(items.Select(item => item.AdjustmentId).ToArray(), ct);
        items = items.Select(item => decisions.TryGetValue(item.AdjustmentId, out var decision)
            ? item with { PhiDecision = decision } : item).ToList();
        var nextCursor = hasMore && items.Count > 0
            ? AdjustmentHistoryCursor.Encode(items[^1].EffectiveDate, items[^1].AdjustmentId)
            : null;

        return Result.Success(new PagedAdjustmentsDto
        {
            Items = items,
            NextCursor = nextCursor,
            HasMore = hasMore
        });
    }
}
