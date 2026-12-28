using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ProtocolOrchardScopeRepository(ApplicationDbContext context) : IProtocolOrchardScopeRepository
{
    public async Task<IReadOnlyList<ProtocolOrchardScope>> LoadAsync(Guid varietyId, CancellationToken ct)
        => await context.ProtocolOrchardScopes.Where(scope => scope.VarietyId == varietyId).ToListAsync(ct);

    public async Task<int> GetNextVersionAsync(Guid varietyId, CancellationToken ct)
        => (await context.VarietyLifecycles.Where(protocol => protocol.VarietyId == varietyId)
            .MaxAsync(protocol => (int?)protocol.Version, ct) ?? 0) + 1;

    public Task<bool> HasRevisionDraftAsync(Guid baseLifecycleId, CancellationToken ct)
        => context.VarietyLifecycles.AnyAsync(
            protocol => protocol.BaseLifecycleId == baseLifecycleId && protocol.Status == ProtocolLifecycleStatus.Draft, ct);

    public Task<bool> HasFinalScopesAsync(Guid varietyId, CancellationToken ct)
        => context.ProtocolOrchardScopes.AnyAsync(
            scope => scope.VarietyId == varietyId && scope.State != ProtocolOrchardScopeState.Proposed, ct);

    public void Add(ProtocolOrchardScope scope) => context.ProtocolOrchardScopes.Add(scope);

    public void RemoveDraftScopes(Guid lifecycleId, IReadOnlyList<ProtocolOrchardScope> loadedScopes)
        => context.ProtocolOrchardScopes.RemoveRange(loadedScopes.Where(
            scope => scope.VarietyLifecycleId == lifecycleId && scope.State == ProtocolOrchardScopeState.Proposed));
}
