#if !NAME_KEY_DROP
using HQSCare.Application.Features.MemberOrchards;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence.Configurations;
#endif
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MemberOrchardRepository(ApplicationDbContext context)
#if NAME_KEY_DROP
    : IMemberOrchardRepository
#else
    : IMemberOrchardRepository, IMemberOrchardLegacyCodes
#endif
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

#if NAME_KEY_DROP
    public Task AddAsync(MemberOrchard orchard, CancellationToken ct) =>
        context.MemberOrchards.AddAsync(orchard, ct).AsTask();
#else
    public async Task<string?> FindNameByCodeAsync(string code, CancellationToken ct)
    {
        return await context.MemberOrchards.AsNoTracking()
            .Where(o => EF.Property<string>(o, LegacyCatalogCodeConfiguration.OrchardCode) == code)
            .Select(o => o.OrchardName)
            .FirstOrDefaultAsync(ct);
    }

    public async Task AddAsync(MemberOrchard orchard, string code, bool codeWasSupplied, CancellationToken ct)
    {
        var entry = await context.MemberOrchards.AddAsync(orchard, ct);
        entry.Property<string>(LegacyCatalogCodeConfiguration.OrchardCode).CurrentValue = code;
        if (codeWasSupplied)
        {
            context.CatalogInsertsWithExplicitCode.Add(orchard);
        }
    }
#endif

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
