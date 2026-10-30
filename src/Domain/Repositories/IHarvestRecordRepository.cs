using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IHarvestRecordRepository
{
    Task<HarvestRecord?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<HarvestRecord?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> HasRecordsForSeasonAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task AddAsync(HarvestRecord record, CancellationToken ct = default);
}
