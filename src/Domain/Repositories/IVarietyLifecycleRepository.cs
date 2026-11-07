using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IVarietyLifecycleRepository
{
    Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default);
    Task<VarietyLifecycle?> GetCurrentByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default);
    Task<bool> ExistsVersionAsync(Guid memberOrchardId, Guid varietyId, int version, CancellationToken ct = default);
    Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default);
    void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion);
}
