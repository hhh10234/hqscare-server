using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class CropSeasonQueries
{
    public async Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
        Guid cropSeasonId,
        Guid ownerId,
        DateOnly todayVn,
        int maxExpectedCares = ICropSeasonQueries.OverviewExpectedCaresHardLimit,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var seasonHeader = await context.CropSeasons
            .AsNoTracking()
            .Where(s => s.Id == cropSeasonId && (Technical ? s.Zone!.MemberOrchard!.OwnerId != null : s.Zone!.MemberOrchard!.OwnerId == ownerId))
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
                    .Select(st => new SeasonalCarePlanActiveStageResponse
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
            return Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.NotFound(cropSeasonId));
        }

        if (!seasonHeader.HasCarePlan || !seasonHeader.CarePlanId.HasValue)
        {
            return Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.NoCarePlan);
        }

        IReadOnlyList<SeasonalCarePlanExpectedCareItemResponse> expectedCares = [];
        if (seasonHeader.ActiveStage is not null)
        {
            var carePlanId = seasonHeader.CarePlanId.Value;
            var activeStageId = seasonHeader.ActiveStage.StageId;
            var memberOrchardId = seasonHeader.MemberOrchardId;
            var isSeasonActive = seasonHeader.SeasonStatusEnum == CropSeasonStatus.Active;
            var reschedules = context.CarePlanAdjustments.AsNoTracking().CurrentApprovedReschedules();
            var pendingTasks = context.CareTasks.PlanGeneratedPendingTasks();

            var rows = await context.ExpectedCares
                .AsNoTracking()
                .Where(ec => ec.CropSeasonStageId == activeStageId)
                .OrderBy(ec => ec.ExpectedDate)
                .ThenBy(ec => ec.Id)
                .Take(maxExpectedCares + 1)
                .Select(ec => new SeasonalCarePlanExpectedCareItemResponse
                {
                    ExpectedCareId = ec.Id,
                    CareActionId = ec.CareActionId,
                    ActionName = ec.CareAction != null ? ec.CareAction.CareType : string.Empty,
                    ActionType = ec.CareAction != null ? ec.CareAction.Recurrence.ToString() : string.Empty,
                    ExpectedDate = ec.ExpectedDate,
                    PendingCareTaskId = isSeasonActive
                        && ec.EnforcementLevel == CareEnforcementLevel.Mandatory
                        && ec.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                        && ec.VerifiedCareTaskId == null
                        && (ec.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                            || reschedules.Any(a => a.SeasonalCarePlan!.CropSeasonId == cropSeasonId
                                && a.TargetCropSeasonStageId == ec.CropSeasonStageId
                                && a.CareActionId == ec.CareActionId
                                && a.AppliedExpectedDate == ec.ExpectedDate))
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
                            .ThenByDescending(a => a.AppliedAt)
                            .ThenByDescending(a => EF.Property<DateTimeOffset>(a, "CreatedAt"))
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
                return Result.Failure<SeasonalCarePlanDetailResponse>(CropSeasonErrors.CarePlanReadLimitExceeded);
            }

            expectedCares = rows;
        }

        return Result.Success(new SeasonalCarePlanDetailResponse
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

    public async Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
        Guid cropSeasonId,
        Guid ownerId,
        int limit,
        AdjustmentHistoryCursor? cursor,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var seasonScope = await context.CropSeasons
            .AsNoTracking()
            .Where(s => s.Id == cropSeasonId && (Technical ? s.Zone!.MemberOrchard!.OwnerId != null : s.Zone!.MemberOrchard!.OwnerId == ownerId))
            .Select(s => new
            {
                CarePlanId = s.CarePlan != null ? s.CarePlan.Id : (Guid?)null
            })
            .FirstOrDefaultAsync(ct);

        if (seasonScope is null)
        {
            return Result.Failure<PagedAdjustmentsResponse>(CropSeasonErrors.NotFound(cropSeasonId));
        }

        if (!seasonScope.CarePlanId.HasValue)
        {
            return Result.Failure<PagedAdjustmentsResponse>(CropSeasonErrors.NoCarePlan);
        }

        var carePlanId = seasonScope.CarePlanId.Value;
        var baseQuery = context.CarePlanAdjustments
            .AsNoTracking()
            .Where(a => a.SeasonalCarePlanId == carePlanId);

        if (cursor is not null)
        {
            var cursorDate = cursor.EffectiveDate;
            var cursorId = cursor.AdjustmentId;
            // Resolve the timestamp within this plan, preserving the public date/id cursor.
            var createdAt = await baseQuery
                .Where(a => a.Id == cursorId && a.EffectiveDate == cursorDate)
                .Select(a => (DateTimeOffset?)EF.Property<DateTimeOffset>(a, "CreatedAt"))
                .SingleOrDefaultAsync(ct);
            if (!createdAt.HasValue)
            {
                return Result.Failure<PagedAdjustmentsResponse>(ValidationError.FromItems([
                    new ValidationErrorItem("cursor", AdjustCarePlanValidationCodes.CursorInvalidFormat,
                        "Pagination cursor does not match this history.")
                ]));
            }

            var cursorTime = createdAt.Value;
            baseQuery = baseQuery.Where(a =>
                a.EffectiveDate < cursorDate ||
                (a.EffectiveDate == cursorDate &&
                 (EF.Property<DateTimeOffset>(a, "CreatedAt") < cursorTime ||
                  (EF.Property<DateTimeOffset>(a, "CreatedAt") == cursorTime && a.Id.CompareTo(cursorId) < 0))));
        }

        var rows = await baseQuery
            .OrderByDescending(a => a.EffectiveDate)
            .ThenByDescending(a => EF.Property<DateTimeOffset>(a, "CreatedAt"))
            .ThenByDescending(a => a.Id)
            .Take(limit + 1)
            .Select(a => new CarePlanAdjustmentResponse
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

        return Result.Success(new PagedAdjustmentsResponse
        {
            Items = items,
            NextCursor = nextCursor,
            HasMore = hasMore
        });
    }
}
