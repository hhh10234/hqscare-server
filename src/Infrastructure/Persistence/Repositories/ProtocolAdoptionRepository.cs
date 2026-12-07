using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ProtocolAdoptionRepository(ApplicationDbContext context)
    : IProtocolAdoptionRepository
{
    public async Task<ProtocolAdoption?> GetByLifecycleAndOrchardAsync(
        Guid varietyLifecycleId,
        Guid memberOrchardId,
        CancellationToken ct = default)
    {
        return await context.ProtocolAdoptions
            .FirstOrDefaultAsync(
                x => x.VarietyLifecycleId == varietyLifecycleId && x.MemberOrchardId == memberOrchardId,
                ct);
    }

    public async Task<IReadOnlyList<ProtocolAdoption>> GetByLifecycleIdAsync(
        Guid varietyLifecycleId,
        CancellationToken ct = default)
    {
        return await context.ProtocolAdoptions
            .Where(x => x.VarietyLifecycleId == varietyLifecycleId)
            .ToListAsync(ct);
    }

    public async Task AddAsync(ProtocolAdoption adoption, CancellationToken ct = default)
    {
        await context.ProtocolAdoptions.AddAsync(adoption, ct);
    }

    public async Task AddRangeAsync(IReadOnlyList<ProtocolAdoption> adoptions, CancellationToken ct = default)
    {
        if (adoptions.Count == 0)
        {
            return;
        }

        await context.ProtocolAdoptions.AddRangeAsync(adoptions, ct);
    }
}
