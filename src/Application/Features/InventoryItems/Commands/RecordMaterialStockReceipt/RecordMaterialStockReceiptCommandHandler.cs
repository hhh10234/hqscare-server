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

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;

internal sealed class RecordMaterialStockReceiptCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IInventoryItemRepository itemRepository,
    IUnitRepository unitRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock,
    IProductUnitResolver resolver) : IRequestHandler<RecordMaterialStockReceiptCommand, Result>
{
    public async Task<Result> Handle(RecordMaterialStockReceiptCommand request, CancellationToken cancellationToken)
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

        if (item.ItemType != InventoryItemType.ConsumableMaterial)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (item.Status == InventoryItemStatus.Retired)
        {
            return Result.Failure(InventoryItemErrors.ItemRetired);
        }

        if (request.PackageUnitId.HasValue)
        {
            var packageUnitCheck = await InventoryItemReferenceRules.CheckPackageUnitAsync(
                unitRepository, request.PackageUnitId.Value, cancellationToken);
            if (packageUnitCheck.IsFailure)
            {
                return packageUnitCheck;
            }
        }

        var packageQuantity = request.PackageQuantity ?? throw new InvalidOperationException("Package quantity is required.");
        var packagePrice = request.PackagePrice ?? throw new InvalidOperationException("Package price is required.");
        var receivedAt = request.ReceivedAt ?? throw new InvalidOperationException("Receipt timestamp is required.");

        var units = await InventoryProductUnitRules.CheckAsync(resolver, item.InputProductId,
            item.StockUnitId, request.PackageUnitId, request.QuantityPerPackage ?? item.ConversionFactor,
            receipt: true, cancellationToken);
        if (units.IsFailure)
        {
            return units;
        }

        var preflight = MaterialStockReceiptRules.ValidateAmounts(
            item, packageQuantity, packagePrice, request.QuantityPerPackage);
        if (preflight.IsFailure)
        {
            return preflight;
        }

        var previousOnHand = item.OnHandQuantity;
        var previousWac = item.WeightedAverageCost;

        var receiptResult = item.RecordStockReceipt(
            packageQuantity,
            packagePrice,
            receivedAt.ToUniversalTime(),
            MovementSourceType.PrivatePurchase,
            sourceReferenceId: null,
            note: request.Note,
            quantityPerPackage: request.QuantityPerPackage,
            packageUnitId: request.PackageUnitId);

        if (receiptResult.IsFailure)
        {
            return receiptResult;
        }

        var movement = item.Movements.Last();

        var changedFields = previousWac != item.WeightedAverageCost
            ? $"{nameof(InventoryItem.OnHandQuantity)},{nameof(InventoryItem.WeightedAverageCost)}"
            : nameof(InventoryItem.OnHandQuantity);

        var beforeSnapshot = new
        {
            OnHandQuantity = previousOnHand,
            WeightedAverageCost = previousWac
        };

        var afterSnapshot = new
        {
            OnHandQuantity = item.OnHandQuantity,
            WeightedAverageCost = item.WeightedAverageCost,
            ReceiptMovementId = movement.Id,
            QuantityPerPackage = movement.QuantityPerPackage,
            PackageUnitId = movement.PackageUnitId
        };

        var history = ChangeHistory.Create(
            entityType: nameof(InventoryItem),
            entityId: item.Id,
            action: "Update",
            changedFields: changedFields,
            oldValues: JsonSerializer.Serialize(beforeSnapshot),
            newValues: JsonSerializer.Serialize(afterSnapshot),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }
}
