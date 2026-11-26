using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IHarvestGradeRepository
{
    Task<HarvestGrade?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<HarvestGrade?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task<HarvestGrade?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    Task<IReadOnlyList<HarvestGrade>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<int> CountByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default);
    Task<IReadOnlyList<HarvestGrade>> GetByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default);
    Task<bool> ExistsByNameAsync(Guid memberOrchardId, Guid varietyId, string gradeName, Guid? excludeId = null, CancellationToken ct = default);
    Task<bool> IsUsedAsync(Guid gradeId, CancellationToken ct = default);
    Task AddAsync(HarvestGrade grade, CancellationToken ct = default);
    void Remove(HarvestGrade grade);
}
