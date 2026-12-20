using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryMovements;

internal sealed class GetInventoryMovementsQueryHandler(
    IOrchardQueries orchardQueries,
    IInventoryItemQueries inventoryItemQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInventoryMovementsQuery, Result<PaginatedList<InventoryMovementResponse>>>
{
    public async Task<Result<PaginatedList<InventoryMovementResponse>>> Handle(
        GetInventoryMovementsQuery request,
        CancellationToken ct)
    {
        // Orchard existence and ownership are verified first; inventory is private to the owner (GBR-81), returning 404 to avoid leaking existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<PaginatedList<InventoryMovementResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var item = await inventoryItemQueries.GetByIdAsync(request.OrchardId, request.ItemId, ct);
        if (item is null)
        {
            return Result.Failure<PaginatedList<InventoryMovementResponse>>(InventoryItemErrors.NotFound(request.ItemId));
        }

        // The period is given in Vietnam calendar days, both ends inclusive.
        DateTimeOffset? fromInclusive = request.FromDate is { } fromDate
            ? VietnamTime.GetStartOfVietnamDay(fromDate)
            : null;
        DateTimeOffset? toExclusive = request.ToDate is { } toDate
            ? VietnamTime.GetStartOfVietnamDay(toDate.AddDays(1))
            : null;

        var page = await inventoryItemQueries.GetMovementsPagedAsync(
            request.OrchardId,
            request.ItemId,
            fromInclusive,
            toExclusive,
            request.PageNumber,
            request.PageSize,
            ct);

        return Result.Success(page);
    }
}
