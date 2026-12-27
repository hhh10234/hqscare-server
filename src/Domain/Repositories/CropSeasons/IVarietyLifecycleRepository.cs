using HQSCare.Domain.Entities;
using HQSCare.Domain.Common;

namespace HQSCare.Domain.Repositories;

public interface IVarietyLifecycleRepository
{
    Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> IsVisibleToOrchardAsync(Guid id, Guid orchardId, CancellationToken ct);
    Task<VarietyLifecycle?> GetCurrentByVarietyAsync(Guid varietyId, CancellationToken ct = default)
        => Task.FromResult<VarietyLifecycle?>(null);
    Task<bool> ExistsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
        => Task.FromResult(false);
    Task<bool> ExistsVersionAsync(Guid varietyId, int version, CancellationToken ct = default)
        => Task.FromResult(false);
    Task<bool> HasOtherPublishedVersionOnOrAfterAsync(Guid varietyId, Guid id, DateOnly effectiveDate, CancellationToken ct);
    Task<Result> CheckCurrentForOrchardAsync(VarietyLifecycle protocol, Guid orchardId, DateOnly today, CancellationToken ct);
    Task<IReadOnlyList<VarietyLifecycle>> GetDueScheduledVersionsAsync(DateOnly todayInVietnam, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VarietyLifecycle>>([]);
    Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default);
    void TrackDraftStageReplacement(VarietyLifecycle lifecycle);
    void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion);
    Task<bool> HasBusinessReferencesAsync(Guid id, CancellationToken ct) => Task.FromResult(true);
    void RemoveDraft(VarietyLifecycle lifecycle) => throw new NotSupportedException();
}
