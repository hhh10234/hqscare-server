using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using HQSCare.Application.Features.InventoryItems.Common;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InventoryItemQueries(ApplicationDbContext context) : IInventoryItemQueries
{
    // Consumable material availability is on-hand minus reserved; tools keep the AvailableQuantity pool.
    private static readonly Expression<Func<InventoryItem, decimal>> AvailableQuantityExpression = x =>
        x.ItemType == InventoryItemType.ConsumableMaterial
            ? x.OnHandQuantity - x.ReservedQuantity
            : x.AvailableQuantity;

    private static readonly Expression<Func<InventoryItem, InventoryItemResponse>> ToDto = x => new InventoryItemResponse(
        x.Id,
        x.MemberOrchardId,
        x.ItemType,
        x.ItemName,
        x.StockUnitId,
        x.StockUnit!.Name,
        x.InputProductId,
        x.InputProduct != null ? x.InputProduct.ProductName : null,
        x.PurchasePackage,
        x.PurchasePackageUnitId,
        x.PurchasePackageUnit != null ? x.PurchasePackageUnit.Name : null,
        x.ConversionFactor,
        x.Movements.Any(m => m.MovementType == MovementType.Receipt),
        x.OnHandQuantity,
        x.ReservedQuantity,
        // Consumable material availability is on-hand minus reserved; tools keep the AvailableQuantity pool.
        x.ItemType == InventoryItemType.ConsumableMaterial
            ? x.OnHandQuantity - x.ReservedQuantity
            : x.AvailableQuantity,
        x.DamagedQuantity,
        x.LostQuantity,
        x.RetiredQuantity,
        x.WeightedAverageCost,
        x.Status,
        x.RowVersion);

    public async Task<InventoryItemResponse?> GetByIdAsync(Guid orchardId, Guid itemId, CancellationToken ct = default)
    {
        return await context.InventoryItems
            .AsNoTracking()
            .Where(x => x.Id == itemId && x.MemberOrchardId == orchardId)
            .Select(ToDto)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<InventoryItemResponse>> GetPagedListAsync(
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
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.InventoryItems
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId);

        if (itemType.HasValue)
        {
            query = query.Where(x => x.ItemType == itemType.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(x => x.ItemName.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var items = await ApplySort(query, sortBy, sortDirection)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(ToDto)
            .ToListAsync(ct);

        return new PaginatedList<InventoryItemResponse>(items, count, pageNumber, pageSize);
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

    public async Task<PaginatedList<InventoryMovementResponse>> GetMovementsPagedAsync(
        Guid orchardId,
        Guid itemId,
        DateTimeOffset? fromInclusive,
        DateTimeOffset? toExclusive,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.InventoryMovements
            .AsNoTracking()
            .Where(x => x.InventoryItemId == itemId && x.InventoryItem!.MemberOrchardId == orchardId);

        if (fromInclusive.HasValue)
        {
            query = query.Where(x => x.MovementDate >= fromInclusive.Value);
        }

        if (toExclusive.HasValue)
        {
            query = query.Where(x => x.MovementDate < toExclusive.Value);
        }

        var count = await query.CountAsync(ct);
        var items = await query
            .OrderBy(x => x.MovementDate)
            .ThenBy(x => x.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(x => new InventoryMovementResponse(
                x.Id,
                x.MovementType,
                x.MovementDate,
                x.Quantity,
                x.PackageQuantity,
                x.PackageUnitId,
                x.PackageUnit != null ? x.PackageUnit.Name : null,
                x.QuantityPerPackage,
                x.UnitPrice,
                x.Amount,
                x.SourceType,
                x.SourceReferenceId,
                x.FromToolStatus,
                x.ToToolStatus,
                x.Reason,
                x.Note))
            .ToListAsync(ct);

        return new PaginatedList<InventoryMovementResponse>(items, count, pageNumber, pageSize);
    }

    // Secondary keys stay ascending whatever the direction, so rows with equal values keep a readable, stable page order (SPEC §21).
    private static IOrderedQueryable<InventoryItem> ApplySort(
        IQueryable<InventoryItem> query,
        InventoryItemSortField sortBy,
        SortDirection sortDirection)
    {
        var descending = sortDirection == SortDirection.Desc;
        var ordered = sortBy switch
        {
            InventoryItemSortField.ItemName => OrderByDirection(query, x => x.ItemName, descending),
            InventoryItemSortField.ItemType => OrderByDirection(query, x => x.ItemType, descending).ThenBy(x => x.ItemName),
            InventoryItemSortField.Status => OrderByDirection(query, x => x.Status, descending).ThenBy(x => x.ItemName),
            InventoryItemSortField.OnHandQuantity => OrderByDirection(query, x => x.OnHandQuantity, descending).ThenBy(x => x.ItemName),
            InventoryItemSortField.AvailableQuantity => OrderByDirection(query, AvailableQuantityExpression, descending).ThenBy(x => x.ItemName),
            _ => throw new ArgumentOutOfRangeException(nameof(sortBy), sortBy, "Unsupported inventory item sort field."),
        };
        return ordered.ThenBy(x => x.Id);
    }

    private static IOrderedQueryable<InventoryItem> OrderByDirection<TKey>(
        IQueryable<InventoryItem> query,
        Expression<Func<InventoryItem, TKey>> keySelector,
        bool descending) =>
        descending ? query.OrderByDescending(keySelector) : query.OrderBy(keySelector);
}
