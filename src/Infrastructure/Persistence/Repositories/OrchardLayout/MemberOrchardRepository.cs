#if !NAME_KEY_DROP
using HQSCare.Application.Features.MemberOrchards;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence.Configurations;
#endif
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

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

    public Task<bool> HasConflictingBoundaryAsync(
        Guid excludedOrchardId, Polygon candidateBoundary, CancellationToken ct = default)
    {
        // Overlaps alone misses containment and equality. Touching does not share interior area.
        return context.MemberOrchards.AsNoTracking().AnyAsync(
            orchard => orchard.Id != excludedOrchardId
                && orchard.Boundary != null
                && orchard.Boundary.Intersects(candidateBoundary)
                && !orchard.Boundary.Touches(candidateBoundary), ct);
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
        var legacyId = await LegacyOwnerOrchard.ResolveIdAsync(context, ownerId, ct);
        return legacyId.HasValue
            ? await context.MemberOrchards.FirstOrDefaultAsync(o => o.OwnerId == ownerId && o.Id == legacyId.Value, ct)
            : null;
    }

    public async Task<IReadOnlyList<MemberOrchard>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var idList = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (idList.Count == 0)
        {
            return [];
        }

        return await context.MemberOrchards
            .Where(o => idList.Contains(o.Id))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<MemberOrchard>> GetActiveOrchardsAsync(CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .Where(o => o.Status == HQSCare.Domain.Enums.OrchardStatus.Active)
            .OrderBy(o => o.OrchardName)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<MemberOrchard>> GetActiveOrchardsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
    {
        var orchardIdsWithVariety = context.Plants
            .Where(p => p.VarietyId == varietyId
                     && p.LifecycleStatus == HQSCare.Domain.Enums.PlantLifecycleStatus.Active
                     && p.PlantPosition != null
                     && p.PlantPosition.PlantingRow != null
                     && p.PlantPosition.PlantingRow.Zone != null)
            .Select(p => p.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId)
            .Distinct();

        return await context.MemberOrchards
            .Where(o => o.Status == HQSCare.Domain.Enums.OrchardStatus.Active
                     && orchardIdsWithVariety.Contains(o.Id))
            .OrderBy(o => o.OrchardName)
            .ToListAsync(ct);
    }
}
