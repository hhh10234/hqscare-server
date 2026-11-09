using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems;

public interface IInventoryItemQueries
{
    Task<InventoryItemDto?> GetByIdAsync(Guid orchardId, Guid itemId, CancellationToken ct = default);

    Task<PaginatedList<InventoryItemDto>> GetPagedListAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        string? searchTerm,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        CancellationToken ct = default);

    Task<PaginatedList<InventoryItemDto>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        string? searchTerm,
        CancellationToken ct = default);
}
