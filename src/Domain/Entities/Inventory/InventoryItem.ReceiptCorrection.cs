using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class InventoryItem
{
    public Result CorrectReceiptPrice(InventoryMovement receipt, decimal unitPrice, decimal amount,
        decimal weightedAverageCost, DateTimeOffset utcNow, string reason)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial || Status != InventoryItemStatus.Active
            || receipt.InventoryItemId != Id || receipt.MovementType != MovementType.Receipt
            || receipt.SourceType != MovementSourceType.PrivatePurchase || OnHandQuantity <= 0)
        {
            return Result.Failure(InventoryItemErrors.ReceiptCorrectionLocked);
        }

        WeightedAverageCost = weightedAverageCost;
        _movements.Add(InventoryMovement.CreateReceiptCorrection(receipt, utcNow, unitPrice, amount, reason));
        return Result.Success();
    }
}
