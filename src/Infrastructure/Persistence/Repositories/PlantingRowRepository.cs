using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PlantingRowRepository(ApplicationDbContext context) : IPlantingRowRepository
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

    public async Task<bool> ExistsByCodeAsync(Guid zoneId, string normalizedCode, CancellationToken ct = default)
    {
        return await context.PlantingRows
            .AnyAsync(r => r.ZoneId == zoneId && r.RowCode == normalizedCode, ct);
    }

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

    public async Task AddAsync(PlantingRow plantingRow, CancellationToken ct = default)
    {
        await context.PlantingRows.AddAsync(plantingRow, ct);
    }

    public void Remove(PlantingRow plantingRow)
    {
        context.PlantingRows.Remove(plantingRow);
    }

    public void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion)
    {
        context.Entry(plantingRow).Property(r => r.RowVersion).OriginalValue = rowVersion;
    }
}
