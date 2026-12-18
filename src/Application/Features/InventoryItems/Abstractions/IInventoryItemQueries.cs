using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.InventoryItems.Common;

namespace HQSCare.Application.Features.InventoryItems;

public interface IInventoryItemQueries
{
    Task<InventoryItemResponse?> GetByIdAsync(Guid orchardId, Guid itemId, CancellationToken ct = default);

    Task<PaginatedList<InventoryItemResponse>> GetPagedListAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        string? searchTerm,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        InventoryItemSortField sortBy,
        SortDirection sortDirection,
        CancellationToken ct = default);

    Task<PaginatedList<InventoryItemResponse>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InventoryItemType? itemType,
        InventoryItemStatus? status,
        string? searchTerm,
        CancellationToken ct = default);

    Task<PaginatedList<InventoryMovementResponse>> GetMovementsPagedAsync(
        Guid orchardId,
        Guid itemId,
        DateTimeOffset? fromInclusive,
        DateTimeOffset? toExclusive,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
