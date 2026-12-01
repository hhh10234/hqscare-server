using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SeasonalCarePlanQueries(ApplicationDbContext context)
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
                s.RowVersion,
                HasCarePlan = s.CarePlan != null,
                CarePlanId = s.CarePlan != null ? s.CarePlan.Id : (Guid?)null,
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
                    IsOverdue = ec.ExpectedDate < todayVn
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
                OriginalRule = a.OriginalRule,
                AdjustedRule = a.AdjustedRule,
                Reason = a.Reason,
                EffectiveDate = a.EffectiveDate,
                NewCycleIntervalDays = a.NewCycleIntervalDays,
                NewOneTimeDate = a.NewOneTimeDate,
                Status = a.Status.ToString(),
                AppliedAt = a.AppliedAt,
                AppliedExpectedDate = a.AppliedExpectedDate,
                AnchorVerifiedDate = a.AnchorVerifiedDate,
                CreatedAt = EF.Property<DateTimeOffset>(a, "CreatedAt")
            })
            .ToListAsync(ct);

        var hasMore = rows.Count > limit;
        var items = hasMore ? rows.Take(limit).ToList() : rows;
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
