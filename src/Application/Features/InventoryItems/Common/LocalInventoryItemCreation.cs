using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.InventoryItems.Common;

internal sealed class LocalInventoryItemCreation(
    IMemberOrchardRepository orchards,
    IUnitRepository units,
    IInventoryItemRepository items,
    IChangeHistoryRepository histories,
    ICurrentUser actor,
    IClientIpProvider ip,
    TimeProvider clock)
{
    public async Task<Result<Unit>> LoadStockUnitAsync(Guid orchardId, Guid unitId, CancellationToken ct)
    {
        var orchard = await orchards.GetByIdAsync(orchardId, ct);
        if (orchard is null || orchard.OwnerId != actor.Id)
        {
            return Result.Failure<Unit>(MemberOrchardErrors.NotFound(orchardId));
        }

        var unit = await units.GetByIdAsync(unitId, ct);
        if (unit is null)
        {
            return Result.Failure<Unit>(UnitErrors.NotFound(unitId));
        }

        return unit.Status == MasterDataStatus.Active
            ? Result.Success(unit)
            : Result.Failure<Unit>(InventoryItemErrors.StockUnitInactive);
    }

    public async Task<Result<LocalInventoryItemResponse>> PersistAsync(InventoryItem item, Unit stockUnit,
        string changedFields, string newValues, CancellationToken ct)
    {
        var nameResult = await InventoryItemReferenceRules.CheckDuplicateNameAsync(
            items, item.MemberOrchardId, item.ItemName, excludedItemId: null, ct);
        if (nameResult.IsFailure)
        {
            return Result.Failure<LocalInventoryItemResponse>(nameResult.Error);
        }

        await items.AddAsync(item, ct);
        await histories.AddAsync(ChangeHistory.Create(
            entityType: "InventoryItem",
            entityId: item.Id,
            action: "Create",
            changedFields: changedFields,
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: actor.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: ip.ClientIp), ct);

        return Result.Success(new LocalInventoryItemResponse(
            id: item.Id,
            memberOrchardId: item.MemberOrchardId,
            itemType: item.ItemType,
            itemName: item.ItemName,
            stockUnitId: item.StockUnitId,
            stockUnitCode: stockUnit.Code,
            stockUnitName: stockUnit.Name,
            conversionFactor: item.ConversionFactor,
            purchasePackage: item.PurchasePackage,
            purchasePackageUnitId: item.PurchasePackageUnitId,
            onHandQuantity: item.OnHandQuantity,
            reservedQuantity: item.ReservedQuantity,
            availableQuantity: item.AvailableQuantity,
            materialAvailableQuantity: item.MaterialAvailableQuantity,
            status: item.Status,
            rowVersionProvider: () => RowVersionHelper.ToBase64(item.RowVersion)));
    }
}
