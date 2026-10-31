using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MemberOrchardRepository(ApplicationDbContext context)
    : IMemberOrchardRepository
{
    public async Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .FirstOrDefaultAsync(o => o.Id == id, ct);
    }

    public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion)
    {
        context.Entry(orchard).Property(o => o.RowVersion).OriginalValue = rowVersion;
    }

    public async Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default)
    {
        // Ownership is resolved through the spatial hierarchy Plant → Position → Row → Zone → Orchard (GBR-34);
        // Plant itself carries no orchard id.
        return await context.Plants
            .Where(p => p.Id == plantId)
            .Select(p => p.PlantPosition!.PlantingRow!.Zone!.MemberOrchard!)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        // Same hierarchy walk as GetByPlantIdAsync, starting one level lower: a position may have no plant yet.
        return await context.PlantPositions
            .Where(pp => pp.Id == plantPositionId)
            .Select(pp => pp.PlantingRow!.Zone!.MemberOrchard!)
            .FirstOrDefaultAsync(ct);
    }
}
