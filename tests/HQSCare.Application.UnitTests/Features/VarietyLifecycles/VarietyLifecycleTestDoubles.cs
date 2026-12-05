using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

public sealed class FakeVarietyLifecycleRepository : IVarietyLifecycleRepository
{
    public List<VarietyLifecycle> Lifecycles { get; } = [];
    public Dictionary<Guid, byte[]> OriginalRowVersions { get; } = [];

    public Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default)
    {
        Lifecycles.Add(lifecycle);
        return Task.CompletedTask;
    }

    public Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.FirstOrDefault(l => l.Id == id));
    }

    public Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.FirstOrDefault(l => l.Id == id));
    }

    public Task<VarietyLifecycle?> GetCurrentByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.FirstOrDefault(l =>
            l.MemberOrchardId == memberOrchardId &&
            l.VarietyId == varietyId &&
            l.IsCurrent));
    }

    public Task<bool> ExistsVersionAsync(Guid memberOrchardId, Guid varietyId, int version, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.Any(l =>
            l.MemberOrchardId == memberOrchardId &&
            l.VarietyId == varietyId &&
            l.Version == version));
    }

    public void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion)
    {
        OriginalRowVersions[lifecycle.Id] = rowVersion;
    }
}

public sealed class FakeVarietyQueries : IVarietyQueries
{
    public Dictionary<Guid, VarietyDto> Varieties { get; } = [];

    public Task<VarietyDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Varieties.GetValueOrDefault(id));
    }

    public Task<PaginatedList<VarietyDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct = default)
    {
        var items = Varieties.Values.ToList();
        return Task.FromResult(new PaginatedList<VarietyDto>(items, items.Count, pageNumber, pageSize));
    }

    public Task<PaginatedList<VarietyNameOptionDto>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct) => throw new NotSupportedException();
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
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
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

    public Task AddAsync(InventoryItem item, CancellationToken ct = default)
    {
        Items.Add(item);
        return Task.CompletedTask;
    }
}

public sealed class FakeVarietyLifecycleQueries : IVarietyLifecycleQueries
{
    public VarietyLifecycleDetailDto? DetailByIdResult { get; set; }
    public VarietyLifecycleDetailDto? CurrentByVarietyResult { get; set; }
    public PaginatedList<VarietyLifecycleSummaryDto>? PagedSummaryResult { get; set; }
    public IReadOnlyList<VarietyLifecycleVersionDto>? VersionsResult { get; set; }

    public Task<VarietyLifecycleDetailDto?> GetDetailByIdAsync(Guid ownerId, Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(DetailByIdResult);
    }

    public Task<VarietyLifecycleDetailDto?> GetCurrentByVarietyAsync(Guid ownerId, Guid varietyId, CancellationToken ct = default)
    {
        return Task.FromResult(CurrentByVarietyResult);
    }

    public Task<PaginatedList<VarietyLifecycleSummaryDto>> GetPagedSummaryAsync(
        Guid ownerId, Guid? varietyId, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        return Task.FromResult(PagedSummaryResult ?? new PaginatedList<VarietyLifecycleSummaryDto>([], 0, pageNumber, pageSize));
    }

    public Task<IReadOnlyList<VarietyLifecycleVersionDto>?> GetVersionsByLifecycleIdAsync(
        Guid ownerId, Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(VersionsResult);
    }
}
