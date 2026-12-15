using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Application.Features.InventoryItems.Common;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakeUnitRepository : IUnitRepository
{
    public List<Unit> Units { get; } = [];

    public Task<Unit?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Units.FirstOrDefault(u => u.Id == id));
    }

    public Task<Unit?> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        return Task.FromResult(Units.FirstOrDefault(u => u.Code == Unit.NormalizeCode(code)));
    }

    public Task<Unit?> GetByNameAsync(string name, Guid? excludedId = null, CancellationToken ct = default)
    {
        return Task.FromResult(Units.FirstOrDefault(u => u.Name == name.Trim() && (!excludedId.HasValue || u.Id != excludedId.Value)));
    }

    public Task<Unit?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        return GetByIdAsync(id, ct);
    }

    public Task AddAsync(Unit unit, CancellationToken ct = default)
    {
        Units.Add(unit);
        return Task.CompletedTask;
    }
}

public sealed class FakeInventoryItemRepository : IInventoryItemRepository
{
    public List<InventoryItem> Items { get; } = [];

    public Task<InventoryItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
    }

    public Task<IReadOnlyList<InventoryItem>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var idSet = ids.ToHashSet();
        IReadOnlyList<InventoryItem> result = Items.Where(i => idSet.Contains(i.Id)).ToList();
        return Task.FromResult(result);
    }

    public Task<InventoryItem?> GetWithMovementsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return GetByIdAsync(id, ct);
    }

    public Task<InventoryItem?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        return GetByIdAsync(id, ct);
    }

    public Task<bool> HasMovementsAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id)?.Movements.Count > 0);
    }

    public Task<bool> HasReceiptMovementsAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id)?.Movements.Any(m => m.MovementType == MovementType.Receipt) == true);
    }

    public Task<bool> ExistsActiveWithNameAsync(
        Guid memberOrchardId, string normalizedName, Guid? excludedItemId = null, CancellationToken ct = default)
    {
        // Mirrors the case-insensitive SQL collation used in production.
        return Task.FromResult(Items.Any(i =>
            i.MemberOrchardId == memberOrchardId &&
            i.Status == InventoryItemStatus.Active &&
            string.Equals(i.ItemName, normalizedName, StringComparison.OrdinalIgnoreCase) &&
            (!excludedItemId.HasValue || i.Id != excludedItemId.Value)));
    }

    public Task<bool> ExistsForInputProductAsync(
        Guid memberOrchardId, Guid inputProductId, Guid? excludedItemId = null, CancellationToken ct = default)
    {
        return Task.FromResult(Items.Any(i =>
            i.MemberOrchardId == memberOrchardId &&
            i.InputProductId == inputProductId &&
            (!excludedItemId.HasValue || i.Id != excludedItemId.Value)));
    }

    public Task<InventoryItem?> GetByOrchardAndProductAsync(
        Guid memberOrchardId, Guid inputProductId, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i =>
            i.MemberOrchardId == memberOrchardId &&
            i.InputProductId == inputProductId));
    }

    public Task AddAsync(InventoryItem item, CancellationToken ct = default)
    {
        Items.Add(item);
        return Task.CompletedTask;
    }
}

public sealed class FakeInventoryItemQueries : IInventoryItemQueries
{
    public InventoryItemResponse? ItemResponse { get; set; }
    public PaginatedList<InventoryItemResponse>? ItemsPagedResponse { get; set; }
    public PaginatedList<InventoryMovementResponse>? MovementsPagedResponse { get; set; }
    public int GetMovementsCallCount { get; private set; }
    public (Guid OrchardId, Guid ItemId, DateTimeOffset? FromInclusive, DateTimeOffset? ToExclusive, int PageNumber, int PageSize, CancellationToken Ct)? LastMovementsRequest { get; private set; }

    public Task<InventoryItemResponse?> GetByIdAsync(Guid orchardId, Guid itemId, CancellationToken ct = default)
    {
        return Task.FromResult(ItemResponse);
    }

    public Task<PaginatedList<InventoryItemResponse>> GetPagedListAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        string? searchTerm,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        InventoryItemSortField sortBy,
        SortDirection sortDirection,
        CancellationToken ct = default)
    {
        return Task.FromResult(ItemsPagedResponse ?? new PaginatedList<InventoryItemResponse>([], 0, pageNumber, pageSize));
    }

    public Task<PaginatedList<InventoryItemResponse>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        string? searchTerm,
        CancellationToken ct = default)
    {
        return GetPagedListAsync(orchardId, pageNumber, pageSize, searchTerm, itemType, status, InventoryItemSortField.ItemName, SortDirection.Asc, ct);
    }

    public Task<PaginatedList<InventoryMovementResponse>> GetMovementsPagedAsync(
        Guid orchardId,
        Guid itemId,
        DateTimeOffset? fromInclusive,
        DateTimeOffset? toExclusive,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        GetMovementsCallCount++;
        LastMovementsRequest = (orchardId, itemId, fromInclusive, toExclusive, pageNumber, pageSize, ct);
        return Task.FromResult(MovementsPagedResponse ?? new PaginatedList<InventoryMovementResponse>([], 0, pageNumber, pageSize));
    }
}
