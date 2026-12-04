using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class InventoryItem
{
    public Result RecordCooperativeReceipt(decimal receivedQuantity, decimal sourceUnitPrice,
        DateTimeOffset now, Guid handoverLineId, decimal? conversionFactor = null)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial || Status != InventoryItemStatus.Active)
        {
            return Result.Failure(InputCoordinationErrors.IncompatibleInventoryItem);
        }

        const decimal maxStock = 99999999999999.9999m;
        const decimal maxAmount = 9999999999999999.99m;
        var factor = conversionFactor ?? 1m;
        if (receivedQuantity <= 0 || receivedQuantity > maxStock || receivedQuantity % 0.0001m != 0 ||
            sourceUnitPrice < 0 || sourceUnitPrice > maxStock || factor <= 0 || factor > maxStock || factor % 0.0001m != 0)
        {
            return Result.Failure(InputCoordinationErrors.ReceiptOutOfRange);
        }

        var stockQuantity = receivedQuantity * factor;
        var stockUnitPrice = sourceUnitPrice / factor;
        if (stockQuantity <= 0 || stockQuantity > maxStock || stockQuantity % 0.0001m != 0 ||
            stockUnitPrice < 0 || stockUnitPrice > maxStock || handoverLineId == Guid.Empty ||
            OnHandQuantity > maxStock - stockQuantity)
        {
            return Result.Failure(InputCoordinationErrors.ReceiptOutOfRange);
        }

        var amount = Math.Round(receivedQuantity * sourceUnitPrice, 2, MidpointRounding.ToEven);
        if (amount > maxAmount)
        {
            return Result.Failure(InputCoordinationErrors.ReceiptOutOfRange);
        }

        var nextCost = OnHandQuantity <= 0 || WeightedAverageCost is null
            ? stockUnitPrice
            : (OnHandQuantity * WeightedAverageCost.Value + stockQuantity * stockUnitPrice) / (OnHandQuantity + stockQuantity);
        WeightedAverageCost = Math.Round(nextCost, 4, MidpointRounding.ToEven);
        OnHandQuantity += stockQuantity;
        _movements.Add(InventoryMovement.CreateCooperativeReceipt(Id, now, stockQuantity,
            Math.Round(stockUnitPrice, 4, MidpointRounding.ToEven), amount, handoverLineId,
            conversionFactor.HasValue ? receivedQuantity : null));
        return Result.Success();
    }
}
