using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MemberOrchardRepository(ApplicationDbContext context)
    : IMemberOrchardRepository
{
    public async Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var orchard = await context.MemberOrchards.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (orchard is not null)
        {
            context.Entry(orchard).Property(o => o.RowVersion).OriginalValue = originalRowVersion;
        }

        return orchard;
    }

    public async Task<MemberOrchard?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default)
    {
        return await context.MemberOrchards.AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrchardCode == normalizedCode, ct);
    }

    public async Task AddAsync(MemberOrchard orchard, CancellationToken ct = default)
    {
        await context.MemberOrchards.AddAsync(orchard, ct);
    }

    public async Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .FirstOrDefaultAsync(o => o.Id == id, ct);
    }

    public async Task<MemberOrchard?> GetByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .AsNoTracking()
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

    public async Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .FirstOrDefaultAsync(o => o.OwnerId == ownerId, ct);
    }
}
