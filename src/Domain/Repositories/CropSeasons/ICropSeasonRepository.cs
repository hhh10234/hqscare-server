using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Repositories;

public interface ICropSeasonRepository
{
    Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<CropSeason?> GetWithZoneByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default) => GetWithPlanAndStagesByIdAsync(id, ct);
    Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default);
    Task<CropSeason?> GetForRenameAsync(Guid id, CancellationToken ct = default)
        => GetWithPlanAndStagesByIdAsync(id, ct);
    Task<bool> CanChangeSetupAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(false);
    void TrackBusinessLink(CropSeason season) { }
    Task<CropSeason?> GetForRoutineCareTaskAsync(Guid id, Guid stageId, Guid? expectedCareId, CancellationToken ct = default)
        => GetWithPlanAndStagesByIdAsync(id, ct);
    Task<CropSeason?> GetForCarePlanApplicationAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        => GetWithPlanAndStagesForUpdateAsync(id, originalRowVersion, ct);
    Task<CropSeason?> GetForStageReviewPrecheckAsync(Guid id, CancellationToken ct = default)
        => GetWithPlanAndStagesByIdAsync(id, ct);
    async Task<(CropSeason? Season, int PreviousReviewsCount)> GetForStageReviewAsync(
        Guid id, Guid stageId, StageReviewDecision decision, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var season = await GetWithPlanAndStagesForUpdateAsync(id, originalRowVersion, ct);
        return (season, season?.Stages.FirstOrDefault(stage => stage.Id == stageId)?.Reviews.Count ?? 0);
    }

    Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default);
    Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default);
    Task<CropSeason?> GetWithPlanAndStagesByAdjustmentIdAsync(Guid adjustmentId, CancellationToken ct = default)
        => Task.FromResult<CropSeason?>(null);
    Task<Guid?> GetSeasonIdByAdjustmentIdAsync(Guid adjustmentId, CancellationToken ct = default)
        => Task.FromResult<Guid?>(null);
    void MarkAdjustmentReviewed(CropSeason season) { }
    Task<ExpectedCare?> GetExpectedCareByIdAsync(Guid expectedCareId, CancellationToken ct = default)
        => Task.FromResult<ExpectedCare?>(null);
    Task AddAsync(CropSeason cropSeason, CancellationToken ct = default);
    void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages);
    void TrackStageReview(CropSeason season, CropSeasonStage currentStage, StageReview review, CropSeasonStage? nextActivatedStage, IReadOnlyList<ExpectedCare> newExpectedCares) { }
}
