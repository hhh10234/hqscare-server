using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;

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

    public Task<bool> ExistsForInputProductAsync(Guid memberOrchardId, Guid inputProductId, CancellationToken ct = default)
    {
        return Task.FromResult(Items.Any(i => i.MemberOrchardId == memberOrchardId && i.InputProductId == inputProductId));
    }

    public Task AddAsync(InventoryItem item, CancellationToken ct = default)
    {
        Items.Add(item);
        return Task.CompletedTask;
    }
}

public sealed class FakeInventoryItemQueries : IInventoryItemQueries
{
    public InventoryItemDto? ItemResponse { get; set; }
    public PaginatedList<InventoryItemDto>? ItemsPagedResponse { get; set; }

    public Task<InventoryItemDto?> GetByIdAsync(Guid orchardId, Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(ItemResponse);
    }

    public Task<PaginatedList<InventoryItemDto>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        string? searchTerm,
        CancellationToken ct = default)
    {
        return Task.FromResult(ItemsPagedResponse ?? new PaginatedList<InventoryItemDto>([], 0, pageNumber, pageSize));
    }
}
