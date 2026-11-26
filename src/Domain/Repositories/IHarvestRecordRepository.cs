using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IHarvestRecordRepository
{
    Task<HarvestRecord?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<HarvestRecord?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task<HarvestRecord?> GetForCorrectionAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    void TrackCorrection(HarvestRecord record, IReadOnlyCollection<Guid> addedGradeIds);
    Task<bool> HasRecordsForSeasonAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task AddAsync(HarvestRecord record, CancellationToken ct = default);
}
