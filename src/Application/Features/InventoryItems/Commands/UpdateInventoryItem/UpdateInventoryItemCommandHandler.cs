using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItem;

internal sealed class UpdateInventoryItemCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IInventoryItemRepository itemRepository,
    IUnitRepository unitRepository,
    IInputProductRepository productRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitResolver resolver) : IRequestHandler<UpdateInventoryItemCommand, Result>
{
    public async Task<Result> Handle(UpdateInventoryItemCommand request, CancellationToken cancellationToken)
    {
        var orchard = await orchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var item = await itemRepository.GetForUpdateAsync(request.ItemId, request.RowVersion, cancellationToken);
        if (item is null || item.MemberOrchardId != orchard.Id)
        {
            return Result.Failure(InventoryItemErrors.NotFound(request.ItemId));
        }

        if (!item.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var before = InventoryItemSnapshot.Of(item);
        var previousPackageUnitId = item.PurchasePackageUnitId;
        var conversionFactor = request.ConversionFactor ?? 1.0m;
        var unitChanged = request.StockUnitId != item.StockUnitId;
        var productChanged = request.InputProductId.HasValue && request.InputProductId != item.InputProductId;
        var packageUnitChanged = request.PurchasePackageUnitId.HasValue && request.PurchasePackageUnitId != previousPackageUnitId;
        var nameChanged = !string.Equals(InventoryItem.NormalizeItemName(request.ItemName), item.ItemName, StringComparison.Ordinal);
        var hasStockMovements = unitChanged && await itemRepository.HasMovementsAsync(item.Id, cancellationToken);
        // The receipt lookup runs only when the factor actually changes (SPEC §22.3).
        var hasReceipts = conversionFactor != item.ConversionFactor
            && await itemRepository.HasReceiptMovementsAsync(item.Id, cancellationToken);

        // The entity rules (retired, tool restrictions, unit lock) run before the reference lookups so they win;
        // a failure result is never saved (ADR-009), so changing the tracked entity first is safe.
        var update = item.UpdateDefinition(
            request.ItemName, request.StockUnitId, request.InputProductId, request.PurchasePackageUnitId,
            conversionFactor, hasStockMovements, hasReceipts);
        if (update.IsFailure)
        {
            return update;
        }

        if (unitChanged)
        {
            var unitCheck = await InventoryItemReferenceRules.CheckStockUnitAsync(
                unitRepository, request.StockUnitId, cancellationToken);
            if (unitCheck.IsFailure)
            {
                return unitCheck;
            }
        }

        if (packageUnitChanged)
        {
            var packageUnitCheck = await InventoryItemReferenceRules.CheckPackageUnitAsync(
                unitRepository, request.PurchasePackageUnitId!.Value, cancellationToken);
            if (packageUnitCheck.IsFailure)
            {
                return packageUnitCheck;
            }
        }

        if (productChanged)
        {
            var productCheck = await InventoryItemReferenceRules.CheckInputProductAsync(
                productRepository, itemRepository, orchard.Id, request.InputProductId!.Value, item.Id, cancellationToken);
            if (productCheck.IsFailure)
            {
                return productCheck;
            }
        }

        var units = await InventoryProductUnitRules.CheckAsync(resolver, item.InputProductId,
            item.StockUnitId, item.PurchasePackageUnitId, item.ConversionFactor, receipt: false, cancellationToken);
        if (units.IsFailure)
        {
            return units;
        }

        if (nameChanged)
        {
            var nameCheck = await InventoryItemReferenceRules.CheckDuplicateNameAsync(
                itemRepository, orchard.Id, request.ItemName, item.Id, cancellationToken);
            if (nameCheck.IsFailure)
            {
                return nameCheck;
            }
        }

        var after = InventoryItemSnapshot.Of(item);
        var changed = ChangedFields(before, after);
        if (changed.Count == 0)
        {
            return Result.Success();
        }

        var history = ChangeHistory.Create(
            entityType: nameof(InventoryItem), entityId: item.Id, action: "Update",
            changedFields: string.Join(",", changed),
            oldValues: JsonSerializer.Serialize(before),
            newValues: JsonSerializer.Serialize(after),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }

    private static List<string> ChangedFields(InventoryItemSnapshot before, InventoryItemSnapshot after)
    {
        List<string> changed = [];
        if (before.ItemName != after.ItemName)
        {
            changed.Add(nameof(InventoryItem.ItemName));
        }

        if (before.StockUnitId != after.StockUnitId)
        {
            changed.Add(nameof(InventoryItem.StockUnitId));
        }

        if (before.InputProductId != after.InputProductId)
        {
            changed.Add(nameof(InventoryItem.InputProductId));
        }

        if (before.PurchasePackage != after.PurchasePackage)
        {
            changed.Add(nameof(InventoryItem.PurchasePackage));
        }

        if (before.PurchasePackageUnitId != after.PurchasePackageUnitId)
        {
            changed.Add(nameof(InventoryItem.PurchasePackageUnitId));
        }

        if (before.ConversionFactor != after.ConversionFactor)
        {
            changed.Add(nameof(InventoryItem.ConversionFactor));
        }

        return changed;
    }
}
