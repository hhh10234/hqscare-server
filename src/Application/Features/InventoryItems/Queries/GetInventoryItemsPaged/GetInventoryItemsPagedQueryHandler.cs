using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;

internal sealed class GetInventoryItemsPagedQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IInventoryItemQueries inventoryItemQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInventoryItemsPagedQuery, Result<PaginatedList<InventoryItemDto>>>
{
    public async Task<Result<PaginatedList<InventoryItemDto>>> Handle(
        GetInventoryItemsPagedQuery request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<InventoryItemDto>>(MemberOrchardErrors.NotFound(request.OrchardId));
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
