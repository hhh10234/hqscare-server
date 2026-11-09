using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInventoryItemRepository
{
    Task<InventoryItem?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<InventoryItem>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task<InventoryItem?> GetWithMovementsByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> ExistsForInputProductAsync(Guid memberOrchardId, Guid inputProductId, CancellationToken ct = default);
    Task AddAsync(InventoryItem item, CancellationToken ct = default);
}
