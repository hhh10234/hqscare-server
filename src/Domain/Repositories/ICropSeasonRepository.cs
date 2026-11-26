using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ICropSeasonRepository
{
    Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<CropSeason?> GetWithZoneByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default) => GetWithPlanAndStagesByIdAsync(id, ct);
    Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default);
    Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default);
    Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default);
    Task AddAsync(CropSeason cropSeason, CancellationToken ct = default);
    void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages);
    void TrackStageReview(CropSeason season, CropSeasonStage currentStage, StageReview review, CropSeasonStage? nextActivatedStage, IReadOnlyList<ExpectedCare> newExpectedCares) { }
}
