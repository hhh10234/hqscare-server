using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ISeasonProductionSummaryRepository
{
    Task<SeasonProductionSummary?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<SeasonProductionSummary?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task<SeasonProductionSummary?> GetByCropSeasonIdAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task<bool> ExistsForCropSeasonAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task AddAsync(SeasonProductionSummary summary, CancellationToken ct = default);
}
