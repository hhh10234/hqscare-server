using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InventoryItemQueries(ApplicationDbContext context) : IInventoryItemQueries
{
    public async Task<InventoryItemDto?> GetByIdAsync(Guid orchardId, Guid id, CancellationToken ct = default)
    {
        var item = await context.InventoryItems
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId && x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.MemberOrchardId,
                x.ItemType,
                x.ItemName,
                x.StockUnitId,
                StockUnitCode = x.StockUnit != null ? x.StockUnit.Code : string.Empty,
                StockUnitName = x.StockUnit != null ? x.StockUnit.Name : string.Empty,
                x.ConversionFactor,
                x.PurchasePackage,
                x.OnHandQuantity,
                x.ReservedQuantity,
                x.AvailableQuantity,
                MaterialAvailableQuantity = x.OnHandQuantity - x.ReservedQuantity,
                x.Status,
                x.RowVersion
            })
            .FirstOrDefaultAsync(ct);

        if (item is null)
        {
            return null;
        }

        return new InventoryItemDto
        {
            Id = item.Id,
            MemberOrchardId = item.MemberOrchardId,
            ItemType = item.ItemType,
            ItemName = item.ItemName,
            StockUnitId = item.StockUnitId,
            StockUnitCode = item.StockUnitCode,
            StockUnitName = item.StockUnitName,
            ConversionFactor = item.ConversionFactor,
            PurchasePackage = item.PurchasePackage,
            OnHandQuantity = item.OnHandQuantity,
            ReservedQuantity = item.ReservedQuantity,
            AvailableQuantity = item.AvailableQuantity,
            MaterialAvailableQuantity = item.MaterialAvailableQuantity,
            Status = item.Status,
            RowVersion = RowVersionHelper.ToBase64(item.RowVersion)
        };
    }

    public async Task<PaginatedList<InventoryItemDto>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        string? searchTerm,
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

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(x => x.ItemName)
            .ThenBy(x => x.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.MemberOrchardId,
                x.ItemType,
                x.ItemName,
                x.StockUnitId,
                StockUnitCode = x.StockUnit != null ? x.StockUnit.Code : string.Empty,
                StockUnitName = x.StockUnit != null ? x.StockUnit.Name : string.Empty,
                x.ConversionFactor,
                x.PurchasePackage,
                x.OnHandQuantity,
                x.ReservedQuantity,
                x.AvailableQuantity,
                MaterialAvailableQuantity = x.OnHandQuantity - x.ReservedQuantity,
                x.Status,
                x.RowVersion
            })
            .ToListAsync(ct);

        var dtos = items.Select(x => new InventoryItemDto
        {
            Id = x.Id,
            MemberOrchardId = x.MemberOrchardId,
            ItemType = x.ItemType,
            ItemName = x.ItemName,
            StockUnitId = x.StockUnitId,
            StockUnitCode = x.StockUnitCode,
            StockUnitName = x.StockUnitName,
            ConversionFactor = x.ConversionFactor,
            PurchasePackage = x.PurchasePackage,
            OnHandQuantity = x.OnHandQuantity,
            ReservedQuantity = x.ReservedQuantity,
            AvailableQuantity = x.AvailableQuantity,
            MaterialAvailableQuantity = x.MaterialAvailableQuantity,
            Status = x.Status,
            RowVersion = RowVersionHelper.ToBase64(x.RowVersion)
        }).ToList();

        return new PaginatedList<InventoryItemDto>(dtos, totalCount, pageNumber, pageSize);
    }
}
