using System.Text.Json;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;

internal sealed class CreateLocalMaterialCommandHandler(
    LocalInventoryItemCreation creation,
    IUnitRepository unitRepository)
    : IRequestHandler<CreateLocalMaterialCommand, Result<LocalInventoryItemResponse>>
{
    public async Task<Result<LocalInventoryItemResponse>> Handle(CreateLocalMaterialCommand request, CancellationToken ct)
    {
        var stockUnit = await creation.LoadStockUnitAsync(request.OrchardId, request.StockUnitId, ct);
        if (stockUnit.IsFailure)
        {
            return Result.Failure<LocalInventoryItemResponse>(stockUnit.Error);
        }

        if (request.PurchasePackageUnitId is { } packageUnitId)
        {
            var packageResult = await InventoryItemReferenceRules.CheckPackageUnitAsync(unitRepository, packageUnitId, ct);
            if (packageResult.IsFailure)
            {
                return Result.Failure<LocalInventoryItemResponse>(packageResult.Error);
            }
        }

        var result = InventoryItem.CreateConsumableMaterial(
            request.OrchardId, request.ItemName, request.StockUnitId, request.ConversionFactor ?? 1m,
            inputProductId: null, purchasePackageUnitId: request.PurchasePackageUnitId);
        if (result.IsFailure)
        {
            return Result.Failure<LocalInventoryItemResponse>(result.Error);
        }

        var item = result.Value;
        var newValues = JsonSerializer.Serialize(new
        {
            item.MemberOrchardId,
            ItemType = item.ItemType.ToString(),
            item.ItemName,
            item.StockUnitId,
            item.ConversionFactor,
            item.PurchasePackage,
            item.PurchasePackageUnitId,
            Status = item.Status.ToString()
        });

        return await creation.PersistAsync(item, stockUnit.Value,
            "MemberOrchardId,ItemType,ItemName,StockUnitId,ConversionFactor,PurchasePackage,PurchasePackageUnitId,Status",
            newValues, ct);
    }
}
