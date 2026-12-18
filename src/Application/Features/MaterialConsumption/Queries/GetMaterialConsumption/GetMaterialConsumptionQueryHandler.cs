using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.MaterialConsumption.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.MaterialConsumption.Queries.GetMaterialConsumption;

internal sealed class GetMaterialConsumptionQueryHandler(
    IOrchardQueries orchardQueries,
    IMaterialConsumptionQueries consumptionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetMaterialConsumptionQuery, Result<MaterialConsumptionReportResponse>>
{
    public async Task<Result<MaterialConsumptionReportResponse>> Handle(GetMaterialConsumptionQuery request, CancellationToken ct)
    {
        // Material consumption is private to the orchard owner (GBR-102); 404 avoids leaking orchard existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<MaterialConsumptionReportResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (request.CropSeasonId is { } cropSeasonId &&
            !await consumptionQueries.CropSeasonBelongsToOrchardAsync(request.OrchardId, cropSeasonId, ct))
        {
            return Result.Failure<MaterialConsumptionReportResponse>(CropSeasonErrors.NotFound(cropSeasonId));
        }

        if (request.ZoneId is { } zoneId &&
            !await orchardQueries.ZoneBelongsToOrchardAsync(request.OrchardId, zoneId, ct))
        {
            return Result.Failure<MaterialConsumptionReportResponse>(ZoneErrors.NotFound(zoneId));
        }

        if (request.InventoryItemId is { } itemId)
        {
            var itemType = await consumptionQueries.GetInventoryItemTypeAsync(request.OrchardId, itemId, ct);
            if (itemType is null)
            {
                return Result.Failure<MaterialConsumptionReportResponse>(InventoryItemErrors.NotFound(itemId));
            }

            // The report covers consumable materials only; tools never record consumed quantities.
            if (itemType != InventoryItemType.ConsumableMaterial)
            {
                return Result.Failure<MaterialConsumptionReportResponse>(InventoryItemErrors.InvalidItemType);
            }
        }

        var report = await consumptionQueries.GetReportAsync(
            request.OrchardId,
            request.CropSeasonId,
            request.ZoneId,
            request.InventoryItemId,
            request.FromDate,
            request.ToDate,
            request.PageNumber,
            request.PageSize,
            ct);
        return Result.Success(report);
    }
}
