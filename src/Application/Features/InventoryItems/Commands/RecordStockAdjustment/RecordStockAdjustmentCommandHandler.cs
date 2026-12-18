using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;

internal sealed class RecordStockAdjustmentCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IInventoryItemRepository itemRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<RecordStockAdjustmentCommand, Result>
{
    public async Task<Result> Handle(RecordStockAdjustmentCommand request, CancellationToken cancellationToken)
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

        var physicalQuantity = request.PhysicalQuantity ?? throw new InvalidOperationException("Physical quantity is required.");
        var reason = request.Reason ?? throw new InvalidOperationException("Adjustment reason is required.");

        var preflight = StockAdjustmentRules.Validate(item, physicalQuantity);
        if (preflight.IsFailure)
        {
            return preflight;
        }

        // A matching count leaves OnHandQuantity unchanged, so EF would issue no UPDATE and the row version check would be skipped.
        if (physicalQuantity == item.OnHandQuantity)
        {
            return Result.Failure(InventoryItemErrors.AdjustmentNoChange);
        }

        var previousOnHand = item.OnHandQuantity;
        var now = clock.GetUtcNow();
        var reasonCode = reason.ToString();

        var adjustResult = item.AdjustStock(physicalQuantity, reasonCode, now, request.Note);
        if (adjustResult.IsFailure)
        {
            return adjustResult;
        }

        var movement = item.Movements.Last();

        var beforeSnapshot = new
        {
            OnHandQuantity = previousOnHand
        };

        var afterSnapshot = new
        {
            OnHandQuantity = item.OnHandQuantity,
            AdjustmentMovementId = movement.Id,
            Delta = movement.Quantity,
            Reason = reasonCode,
            UnitPrice = movement.UnitPrice,
            Amount = movement.Amount
        };

        var history = ChangeHistory.Create(
            entityType: nameof(InventoryItem),
            entityId: item.Id,
            action: "Update",
            changedFields: nameof(InventoryItem.OnHandQuantity),
            oldValues: JsonSerializer.Serialize(beforeSnapshot),
            newValues: JsonSerializer.Serialize(afterSnapshot),
            reason: reasonCode,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }
}
