using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PlantPositionRepository(ApplicationDbContext context) : IPlantPositionRepository
{
    public async Task<PlantPosition?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.PlantPositions
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<IReadOnlyList<PlantPosition>> GetByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        return await context.PlantPositions
            .Where(p => p.PlantingRowId == rowId)
            .OrderBy(p => p.PositionCode)
            .ToListAsync(ct);
    }

    public async Task<int> GetCountByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        return await context.PlantPositions
            .CountAsync(p => p.PlantingRowId == rowId, ct);
    }

    public async Task<int> GetMaxPositionCodeByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        var max = await context.PlantPositions
            .Where(p => p.PlantingRowId == rowId)
            .MaxAsync(p => (int?)p.PositionCode, ct);

        return max ?? 0;
    }

    public Task<bool> HasSoftDeletedByRowIdAsync(Guid rowId, CancellationToken ct = default) =>
        context.PlantPositions
            .IgnoreQueryFilters()
            .AnyAsync(p => p.PlantingRowId == rowId && p.IsDeleted, ct);

    public async Task AddAsync(PlantPosition plantPosition, CancellationToken ct = default)
    {
        await context.PlantPositions.AddAsync(plantPosition, ct);
    }

    public async Task AddRangeAsync(IEnumerable<PlantPosition> plantPositions, CancellationToken ct = default)
    {
        await context.PlantPositions.AddRangeAsync(plantPositions, ct);
    }

    public void Remove(PlantPosition plantPosition)
    {
        context.PlantPositions.Remove(plantPosition);
    }

    public void RemoveRange(IEnumerable<PlantPosition> plantPositions)
    {
        context.PlantPositions.RemoveRange(plantPositions);
    }

    public void SetOriginalRowVersion(PlantPosition plantPosition, byte[] rowVersion)
    {
        context.Entry(plantPosition).Property(p => p.RowVersion).OriginalValue = rowVersion;
    }
}
