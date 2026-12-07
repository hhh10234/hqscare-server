using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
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

    public async Task<InventoryItem?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var item = await context.InventoryItems.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is not null)
        {
            context.Entry(item).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return item;
    }

    public async Task<bool> HasMovementsAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InventoryMovements.AnyAsync(m => m.InventoryItemId == id, ct);
    }

    // The default conversion factor locks after the first receipt of any source (SPEC §22.3).
    public async Task<bool> HasReceiptMovementsAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InventoryMovements
            .AnyAsync(m => m.InventoryItemId == id && m.MovementType == MovementType.Receipt, ct);
    }

    // Equality runs in SQL so the database collation decides case-insensitivity (SPEC §22.6).
    public async Task<bool> ExistsActiveWithNameAsync(
        Guid memberOrchardId, string normalizedName, Guid? excludedItemId = null, CancellationToken ct = default)
    {
        return await context.InventoryItems
            .AnyAsync(x => x.MemberOrchardId == memberOrchardId
                && x.Status == InventoryItemStatus.Active
                && x.ItemName == normalizedName
                && (!excludedItemId.HasValue || x.Id != excludedItemId.Value), ct);
    }

    public async Task<bool> ExistsForInputProductAsync(
        Guid memberOrchardId, Guid inputProductId, Guid? excludedItemId = null, CancellationToken ct = default)
    {
        return await context.InventoryItems
            .AnyAsync(x => x.MemberOrchardId == memberOrchardId && x.InputProductId == inputProductId
                && (!excludedItemId.HasValue || x.Id != excludedItemId.Value), ct);
    }

    public async Task<InventoryItem?> GetByOrchardAndProductAsync(
        Guid memberOrchardId, Guid inputProductId, CancellationToken ct = default)
    {
        return await context.InventoryItems
            .Include(x => x.StockUnit)
            .FirstOrDefaultAsync(x => x.MemberOrchardId == memberOrchardId
                && x.InputProductId == inputProductId
                && x.Status == HQSCare.Domain.Enums.InventoryItemStatus.Active, ct);
    }

    public async Task AddAsync(InventoryItem item, CancellationToken ct = default)
    {
        await context.InventoryItems.AddAsync(item, ct);
    }
}
