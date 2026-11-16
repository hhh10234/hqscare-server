using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;

internal static class ToolPurchaseRules
{
    public const decimal MaxDecimal184 = 99_999_999_999_999.9999m;
    public const decimal MaxAmount = 9999999999999999.99m;

    public static Result<decimal> Validate(InventoryItem item, int quantity, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (quantity <= 0)
        {
            return Result.Failure<decimal>(InventoryItemErrors.InvalidToolQuantity);
        }

        if (amount < 0m)
        {
            return Result.Failure<decimal>(InventoryItemErrors.InvalidToolPrice);
        }

        if (amount > MaxAmount || decimal.Round(amount, 2, MidpointRounding.ToEven) != amount)
        {
            return Result.Failure<decimal>(InventoryItemErrors.ToolPurchaseValueOutOfRange);
        }

        if (item.AvailableQuantity < 0m || item.AvailableQuantity > MaxDecimal184 || decimal.Round(item.AvailableQuantity, 4, MidpointRounding.ToEven) != item.AvailableQuantity)
        {
            return Result.Failure<decimal>(InventoryItemErrors.ToolPurchaseValueOutOfRange);
        }

        decimal projectedAvailable = item.AvailableQuantity + quantity;
        if (projectedAvailable > MaxDecimal184 || decimal.Round(projectedAvailable, 4, MidpointRounding.ToEven) != projectedAvailable)
        {
            return Result.Failure<decimal>(InventoryItemErrors.ToolPurchaseValueOutOfRange);
        }

        decimal rawUnitPrice = amount / quantity;
        decimal storageRoundedUnitPrice = decimal.Round(rawUnitPrice, 4, MidpointRounding.ToEven);

        if (rawUnitPrice < 0m || rawUnitPrice > MaxDecimal184 || storageRoundedUnitPrice < 0m || storageRoundedUnitPrice > MaxDecimal184)
        {
            return Result.Failure<decimal>(InventoryItemErrors.ToolPurchaseValueOutOfRange);
        }

        if (decimal.Round(quantity * rawUnitPrice, 2, MidpointRounding.ToEven) != amount)
        {
            return Result.Failure<decimal>(InventoryItemErrors.ToolPurchaseValueOutOfRange);
        }

        return Result.Success(rawUnitPrice);
    }
}
