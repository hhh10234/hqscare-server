#if !NAME_KEY_DROP
using HQSCare.Application.Features.Orchards;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence.Configurations;
#endif
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PlantingRowRepository(ApplicationDbContext context)
#if NAME_KEY_DROP
    : IPlantingRowRepository
#else
    : IPlantingRowRepository, IPlantingRowLegacyCodes
#endif
{
    public async Task<PlantingRow?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.PlantingRows
            .Include(r => r.Positions)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public async Task<bool> ExistsInZoneAsync(Guid plantingRowId, Guid zoneId, CancellationToken ct = default)
    {
        return await context.PlantingRows
            .AnyAsync(r => r.Id == plantingRowId && r.ZoneId == zoneId, ct);
    }

    public async Task<int?> GetVertexCountByIdAsync(Guid plantingRowId, Guid? zoneId = null, CancellationToken ct = default)
    {
        var query = context.PlantingRows.Where(r => r.Id == plantingRowId);
        if (zoneId.HasValue)
        {
            query = query.Where(r => r.ZoneId == zoneId.Value);
        }

        return await query
            .Select(r => (int?)r.RowLineGeometry.NumPoints)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<PlantingRow>> GetByZoneIdAsync(Guid zoneId, CancellationToken ct = default)
    {
        return await context.PlantingRows
            .Include(r => r.Positions)
            .Where(r => r.ZoneId == zoneId)
            .ToListAsync(ct);
    }

#if !NAME_KEY_DROP
    public Task<bool> ExistsByCodeAsync(Guid zoneId, string normalizedCode, CancellationToken ct) =>
        context.PlantingRows.AnyAsync(r => r.ZoneId == zoneId &&
            EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode) == normalizedCode, ct);
#endif

    public async Task<bool> HasAssociatedHistoryAsync(Guid plantingRowId, CancellationToken ct = default)
    {
        if (await context.CareTasks.AnyAsync(x => x.TargetRowId == plantingRowId, ct))
        {
            return true;
        }

        if (await context.Findings.AnyAsync(x => x.AffectedRowId == plantingRowId, ct))
        {
            return true;
        }

        if (await context.InspectionResults.AnyAsync(x => x.TargetRowId == plantingRowId, ct))
        {
            return true;
        }

        return false;
    }

#if NAME_KEY_DROP
    public Task AddAsync(PlantingRow plantingRow, CancellationToken ct) =>
        context.PlantingRows.AddAsync(plantingRow, ct).AsTask();
#else
    public async Task AddAsync(PlantingRow plantingRow, string code, bool codeWasSupplied, CancellationToken ct)
    {
        var entry = await context.PlantingRows.AddAsync(plantingRow, ct);
        entry.Property<string>(LegacyCatalogCodeConfiguration.RowCode).CurrentValue = code;
        if (codeWasSupplied)
        {
            context.CatalogInsertsWithExplicitCode.Add(plantingRow);
        }
    }

    public string GetTrackedCode(PlantingRow plantingRow) =>
        context.Entry(plantingRow).Property<string>(LegacyCatalogCodeConfiguration.RowCode).CurrentValue;
#endif

    public void Remove(PlantingRow plantingRow)
    {
        context.PlantingRows.Remove(plantingRow);
    }

    public void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion)
    {
        context.Entry(plantingRow).Property(r => r.RowVersion).OriginalValue = rowVersion;
    }
}
