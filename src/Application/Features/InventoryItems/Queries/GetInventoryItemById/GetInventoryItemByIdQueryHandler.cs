using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemById;

internal sealed class GetInventoryItemByIdQueryHandler(
    IOrchardQueries orchardQueries,
    IInventoryItemQueries inventoryItemQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInventoryItemByIdQuery, Result<InventoryItemResponse>>
{
    public async Task<Result<InventoryItemResponse>> Handle(
        GetInventoryItemByIdQuery request,
        CancellationToken ct)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<InventoryItemResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var item = await inventoryItemQueries.GetByIdAsync(request.OrchardId, request.ItemId, ct);
        if (item is null)
        {
            return Result.Failure<InventoryItemResponse>(InventoryItemErrors.NotFound(request.ItemId));
        }

        return Result.Success(item);
    }
}
