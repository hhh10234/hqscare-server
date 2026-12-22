using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;

internal sealed class RecordToolPurchaseCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IInventoryItemRepository itemRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<RecordToolPurchaseCommand, Result>
{
    public async Task<Result> Handle(RecordToolPurchaseCommand request, CancellationToken cancellationToken)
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

        if (item.ItemType != InventoryItemType.ReusableTool)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (item.Status == InventoryItemStatus.Retired)
        {
            return Result.Failure(InventoryItemErrors.ItemRetired);
        }

        var quantity = request.Quantity ?? throw new InvalidOperationException("Quantity is required.");
        var amount = request.Amount ?? throw new InvalidOperationException("Amount is required.");
        var purchasedAt = request.PurchasedAt ?? throw new InvalidOperationException("Purchase timestamp is required.");

        var preflight = ToolPurchaseRules.Validate(item, quantity, amount);
        if (preflight.IsFailure)
        {
            return Result.Failure(preflight.Error);
        }

        var rawUnitPrice = preflight.Value;
        var previousAvailable = item.AvailableQuantity;

        var purchaseResult = item.RecordToolPurchase(
            quantity,
            rawUnitPrice,
            purchasedAt.ToUniversalTime(),
            MovementSourceType.PrivatePurchase,
            sourceReferenceId: null,
            note: request.Note);

        if (purchaseResult.IsFailure)
        {
            return purchaseResult;
        }

        var movement = item.Movements.Last();

        var beforeSnapshot = new
        {
            AvailableQuantity = previousAvailable
        };

        var afterSnapshot = new
        {
            AvailableQuantity = item.AvailableQuantity,
            ToolPurchaseMovementId = movement.Id,
            Quantity = quantity,
            Amount = amount,
            PurchasedAt = purchasedAt.ToUniversalTime(),
            SourceType = nameof(MovementSourceType.PrivatePurchase)
        };

        var history = ChangeHistory.Create(
            entityType: nameof(InventoryItem),
            entityId: item.Id,
            action: "Update",
            changedFields: nameof(InventoryItem.AvailableQuantity),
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
