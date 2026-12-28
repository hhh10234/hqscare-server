using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IProtocolOrchardScopeRepository
{
    Task<IReadOnlyList<ProtocolOrchardScope>> LoadAsync(Guid varietyId, CancellationToken ct);
    Task<int> GetNextVersionAsync(Guid varietyId, CancellationToken ct);
    Task<bool> HasRevisionDraftAsync(Guid baseLifecycleId, CancellationToken ct);
    Task<bool> HasFinalScopesAsync(Guid varietyId, CancellationToken ct);
    void Add(ProtocolOrchardScope scope);
    void RemoveDraftScopes(Guid lifecycleId, IReadOnlyList<ProtocolOrchardScope> loadedScopes);
}
