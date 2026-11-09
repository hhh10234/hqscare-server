using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemById;

internal sealed class GetInventoryItemByIdQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IInventoryItemQueries inventoryItemQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInventoryItemByIdQuery, Result<InventoryItemDto>>
{
    public async Task<Result<InventoryItemDto>> Handle(
        GetInventoryItemByIdQuery request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<InventoryItemDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var item = await inventoryItemQueries.GetByIdAsync(request.OrchardId, request.ItemId, ct);
        if (item is null)
        {
            return Result.Failure<InventoryItemDto>(InventoryItemErrors.NotFound(request.ItemId));
        }

        return Result.Success(item);
    }
}
