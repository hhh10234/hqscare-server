using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InventoryItemRepository(ApplicationDbContext context)
    : IInventoryItemRepository
{
    public async Task<InventoryItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InventoryItems
            .Include(x => x.StockUnit)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<IReadOnlyList<InventoryItem>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
        {
            return [];
        }

        return await context.InventoryItems
            .Include(x => x.StockUnit)
            .Where(x => idList.Contains(x.Id))
            .ToListAsync(ct);
    }

    public async Task<InventoryItem?> GetWithMovementsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InventoryItems
            .Include(x => x.Movements)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<bool> ExistsForInputProductAsync(Guid memberOrchardId, Guid inputProductId, CancellationToken ct = default)
    {
        return await context.InventoryItems
            .AnyAsync(x => x.MemberOrchardId == memberOrchardId && x.InputProductId == inputProductId, ct);
    }

    public async Task AddAsync(InventoryItem item, CancellationToken ct = default)
    {
        await context.InventoryItems.AddAsync(item, ct);
    }
}
