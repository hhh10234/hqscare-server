using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.InventoryItems.Common;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItems;

public sealed record GetInventoryItemsQuery(
    Guid OrchardId,
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    InventoryItemType? ItemType = null,
    InventoryItemStatus? Status = null,
    InventoryItemSortField? SortBy = null,
    SortDirection? SortDirection = null) : IQuery<Result<PaginatedList<InventoryItemResponse>>>, IPaginatedQuery;
