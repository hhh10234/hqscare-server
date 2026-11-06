using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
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
    TimeProvider clock) : IRequestHandler<UpdateInventoryItemCommand, Result>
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
        var unitChanged = request.StockUnitId != item.StockUnitId;
        var productChanged = request.InputProductId.HasValue && request.InputProductId != item.InputProductId;
        var hasStockMovements = unitChanged && await itemRepository.HasMovementsAsync(item.Id, cancellationToken);

        // The entity rules (retired, tool restrictions, unit lock) run before the reference lookups so they win;
        // a failure result is never saved (ADR-009), so changing the tracked entity first is safe.
        var update = item.UpdateDefinition(
            request.ItemName, request.StockUnitId, request.InputProductId, request.PurchasePackage,
            request.ConversionFactor ?? 1.0m, hasStockMovements);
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

        if (productChanged)
        {
            var productCheck = await InventoryItemReferenceRules.CheckInputProductAsync(
                productRepository, itemRepository, orchard.Id, request.InputProductId!.Value, item.Id, cancellationToken);
            if (productCheck.IsFailure)
            {
                return productCheck;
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

        if (before.ConversionFactor != after.ConversionFactor)
        {
            changed.Add(nameof(InventoryItem.ConversionFactor));
        }

        return changed;
    }
}
