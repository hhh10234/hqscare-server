using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;

public sealed record GetInventoryItemsPagedQuery(
    Guid OrchardId,
    int PageNumber = 1,
    int PageSize = 20,
    InventoryItemType? ItemType = null,
    InventoryItemStatus? Status = null,
    string? SearchTerm = null) : IQuery<Result<PaginatedList<InventoryItemResponse>>>, IPaginatedQuery;
