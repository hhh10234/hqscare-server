using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;

internal sealed class GetInventoryItemsPagedQueryHandler(
    IOrchardQueries orchardQueries,
    IInventoryItemQueries inventoryItemQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInventoryItemsPagedQuery, Result<PaginatedList<InventoryItemResponse>>>
{
    public async Task<Result<PaginatedList<InventoryItemResponse>>> Handle(
        GetInventoryItemsPagedQuery request,
        CancellationToken ct)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<PaginatedList<InventoryItemResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var result = await inventoryItemQueries.GetPagedAsync(
            request.OrchardId,
            request.PageNumber,
            request.PageSize,
            request.ItemType,
            request.Status,
            request.SearchTerm,
            ct);

        return Result.Success(result);
    }
}
