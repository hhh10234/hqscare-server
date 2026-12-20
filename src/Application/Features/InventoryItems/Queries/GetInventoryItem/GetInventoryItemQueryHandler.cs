using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItem;

internal sealed class GetInventoryItemQueryHandler(
    IOrchardQueries orchardQueries,
    IInventoryItemQueries inventoryItemQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInventoryItemQuery, Result<InventoryItemResponse>>
{
    public async Task<Result<InventoryItemResponse>> Handle(
        GetInventoryItemQuery request,
        CancellationToken ct)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<InventoryItemResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        // The query filters by orchard too, so an item of another orchard is reported as not found.
        var item = await inventoryItemQueries.GetByIdAsync(request.OrchardId, request.ItemId, ct);
        return item is null
            ? Result.Failure<InventoryItemResponse>(InventoryItemErrors.NotFound(request.ItemId))
            : Result.Success(item);
    }
}
