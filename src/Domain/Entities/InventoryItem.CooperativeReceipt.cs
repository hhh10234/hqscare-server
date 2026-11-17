using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class InventoryItem
{
    public Result RecordCooperativeReceipt(decimal stockQuantity, decimal stockUnitPrice,
        DateTimeOffset now, Guid handoverLineId)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial || Status != InventoryItemStatus.Active)
        {
            return Result.Failure(InputCoordinationErrors.IncompatibleInventoryItem);
        }

        const decimal maxStock = 99999999999999.9999m;
        const decimal maxAmount = 9999999999999999.99m;
        if (stockQuantity <= 0 || stockQuantity > maxStock || stockQuantity % 0.0001m != 0 ||
            stockUnitPrice < 0 || stockUnitPrice > maxStock || handoverLineId == Guid.Empty ||
            OnHandQuantity > maxStock - stockQuantity)
        {
            return Result.Failure(InputCoordinationErrors.ReceiptOutOfRange);
        }

        var amount = Math.Round(stockQuantity * stockUnitPrice, 2, MidpointRounding.ToEven);
        if (amount > maxAmount)
        {
            return Result.Failure(InputCoordinationErrors.ReceiptOutOfRange);
        }

        var nextCost = OnHandQuantity <= 0 || WeightedAverageCost is null
            ? stockUnitPrice
            : (OnHandQuantity * WeightedAverageCost.Value + stockQuantity * stockUnitPrice) / (OnHandQuantity + stockQuantity);
        WeightedAverageCost = Math.Round(nextCost, 4, MidpointRounding.ToEven);
        OnHandQuantity += stockQuantity;
        _movements.Add(InventoryMovement.CreateCooperativeReceipt(Id, now, stockQuantity, stockUnitPrice, amount, handoverLineId));
        return Result.Success();
    }
}
