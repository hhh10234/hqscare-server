using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.CorrectMaterialReceiptPrice;

internal sealed class CorrectMaterialReceiptPriceCommandHandler(
    IInventoryItemRepository inventory, IMemberOrchardRepository orchards, IChangeHistoryRepository history,
    ICurrentUser user, TimeProvider clock, IClientIpProvider ip) : IRequestHandler<CorrectMaterialReceiptPriceCommand, Result>
{
    public async Task<Result> Handle(CorrectMaterialReceiptPriceCommand command, CancellationToken ct)
    {
        var orchard = await orchards.GetByIdAsync(command.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != user.Id)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(command.OrchardId));
        }
        var item = await inventory.GetForUpdateAsync(command.ItemId, command.RowVersion, ct);
        if (item is null || item.MemberOrchardId != orchard.Id)
        {
            return Result.Failure(InventoryItemErrors.NotFound(command.ItemId));
        }
        if (!item.RowVersion.AsSpan().SequenceEqual(command.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var basis = await inventory.GetReceiptCorrectionBasisAsync(item.Id, command.ReceiptId, ct);
        if (basis is null)
        {
            return Result.Failure(InventoryItemErrors.ReceiptNotFound);
        }
        var receipt = basis.Receipt;
        if (basis.IsLocked || basis.TotalQuantity <= 0 || basis.TotalQuantity != item.OnHandQuantity
            || receipt.PackageQuantity is not > 0 || receipt.Amount is null || receipt.SourceType != MovementSourceType.PrivatePurchase)
        {
            return Result.Failure(InventoryItemErrors.ReceiptCorrectionLocked);
        }

        var packages = receipt.PackageQuantity.Value;
        var amount = decimal.Round(packages * command.PackagePrice, 2);
        var stockUnitPrice = decimal.Round(command.PackagePrice * packages / receipt.Quantity, 4);
        var weightedAverageCost = decimal.Round((basis.TotalAmount - receipt.Amount.Value + amount) / basis.TotalQuantity, 4);
        if (amount <= 0 || amount > MaterialStockReceiptRules.MaxAmount
            || stockUnitPrice <= 0 || stockUnitPrice > MaterialStockReceiptRules.MaxDecimal184
            || weightedAverageCost < 0 || weightedAverageCost > MaterialStockReceiptRules.MaxDecimal184)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        var before = item.WeightedAverageCost;
        var now = clock.GetUtcNow();
        var result = item.CorrectReceiptPrice(receipt, stockUnitPrice, amount, weightedAverageCost, now, command.Reason);
        if (result.IsFailure)
        {
            return result;
        }

        inventory.TouchReceiptCorrection(item);
        await history.AddAsync(ChangeHistory.Create(nameof(InventoryItem), item.Id, "Update", nameof(InventoryItem.WeightedAverageCost),
            JsonSerializer.Serialize(new { WeightedAverageCost = before, ReceiptMovementId = receipt.Id, receipt.Amount }),
            JsonSerializer.Serialize(new { item.WeightedAverageCost, ReceiptMovementId = receipt.Id,
                CorrectionMovementId = item.Movements.Last().Id, Amount = amount }),
            reason: command.Reason.Trim(), changedBy: user.Id, actorType: ActorType.User,
            changedAt: now, clientIp: ip.ClientIp), ct);
        return Result.Success();
    }
}
