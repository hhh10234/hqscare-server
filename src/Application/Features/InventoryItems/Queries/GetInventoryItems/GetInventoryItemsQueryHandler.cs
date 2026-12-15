using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.InventoryItems.Common;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItems;

internal sealed class GetInventoryItemsQueryHandler(
    IOrchardQueries orchardQueries,
    IInventoryItemQueries inventoryItemQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInventoryItemsQuery, Result<PaginatedList<InventoryItemResponse>>>
{
    public async Task<Result<PaginatedList<InventoryItemResponse>>> Handle(
        GetInventoryItemsQuery request,
        CancellationToken ct)
    {
        // Inventory is private to the orchard owner (GBR-81); another owner's orchard reads as not found.
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<PaginatedList<InventoryItemResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var page = await inventoryItemQueries.GetPagedListAsync(
            request.OrchardId,
            request.PageNumber,
            request.PageSize,
            request.SearchTerm,
            request.ItemType,
            request.Status,
            request.SortBy ?? InventoryItemSortField.ItemName,
            request.SortDirection ?? SortDirection.Asc,
            ct);
        return Result.Success(page);
    }
}
