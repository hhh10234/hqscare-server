using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons;

public interface ICropSeasonQueries
{
    public const int OverviewExpectedCaresHardLimit = 200;
    public const int DefaultHistoryLimit = 20;
    public const int MaxHistoryLimit = 50;

    Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default);
    Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(GetCropSeasonsPagedQuery query, Guid ownerId, CancellationToken ct = default);
    Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default);
    Task<bool> HasUnfinishedTasksForStageAsync(Guid cropSeasonStageId, CancellationToken ct = default) => Task.FromResult(false);

    Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default);
    Task<CropSeasonComparisonResponse?> CompareSeasonsAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default);

    /// <summary>
    /// Queries for crop season production results.
    /// Returns null when the crop season does not exist; asOfDate is today in Vietnam time and closes the tool-spending period of a season that is not closed.
    /// </summary>
    Task<CropSeasonProductionResultsResponse?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default);

    /// <summary>
    /// Bounded pure read-only query port for UC-049 seasonal care plan overview and adjustments history.
    /// </summary>
    Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
        Guid cropSeasonId,
        Guid ownerId,
        DateOnly todayVn,
        int maxExpectedCares = OverviewExpectedCaresHardLimit,
        CancellationToken ct = default);

    Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
        Guid cropSeasonId,
        Guid ownerId,
        int limit,
        AdjustmentHistoryCursor? cursor,
        CancellationToken ct = default);
}
