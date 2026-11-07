using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyLifecycleRepository(ApplicationDbContext context)
    : IVarietyLifecycleRepository
{
    public async Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .Include(x => x.Stages)
                .ThenInclude(s => s.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
                        .ThenInclude(ca => ca.DefaultInventoryItem)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<VarietyLifecycle?> GetCurrentByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .Include(x => x.Stages)
                .ThenInclude(s => s.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
                        .ThenInclude(ca => ca.DefaultInventoryItem)
            .FirstOrDefaultAsync(x => x.MemberOrchardId == memberOrchardId && x.VarietyId == varietyId && x.IsCurrent, ct);
    }

    public async Task<bool> ExistsVersionAsync(Guid memberOrchardId, Guid varietyId, int version, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .AnyAsync(x => x.MemberOrchardId == memberOrchardId && x.VarietyId == varietyId && x.Version == version, ct);
    }

    public async Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default)
    {
        await context.VarietyLifecycles.AddAsync(lifecycle, ct);
    }

    public void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion)
    {
        context.Entry(lifecycle).Property(x => x.RowVersion).OriginalValue = rowVersion;
    }
}
