using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons;

/// <summary>
/// Bounded pure read-only query port for UC-049 seasonal care plan overview and adjustments history.
/// Infrastructure implementations must enforce ownership isolation (<c>season.Zone.MemberOrchard.OwnerId == ownerId</c>),
/// <c>AsNoTracking()</c> projection directly to DTOs, hard read bounds, and zero side effects.
/// </summary>
public interface ISeasonalCarePlanQueries
{
    public const int OverviewExpectedCaresHardLimit = 200;
    public const int DefaultHistoryLimit = 20;
    public const int MaxHistoryLimit = 50;

    Task<Result<SeasonalCarePlanDetailDto>> GetOverviewAsync(
        Guid cropSeasonId,
        Guid ownerId,
        DateOnly todayVn,
        int maxExpectedCares = OverviewExpectedCaresHardLimit,
        CancellationToken ct = default);

    Task<Result<PagedAdjustmentsDto>> GetAdjustmentsHistoryAsync(
        Guid cropSeasonId,
        Guid ownerId,
        int limit,
        AdjustmentHistoryCursor? cursor,
        CancellationToken ct = default);
}

