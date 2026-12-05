using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;

internal static class MaterialStockReceiptRules
{
    public const decimal MaxDecimal184 = 99_999_999_999_999.9999m;
    public const decimal MinSignedDecimal184 = -99_999_999_999_999.9999m;
    public const decimal MaxAmount = 9999999999999999.99m;

    public static Result ValidateAmounts(
        InventoryItem item, decimal packageQuantity, decimal packagePrice, decimal? quantityPerPackage = null)
    {
        ArgumentNullException.ThrowIfNull(item);

        // A receipt may override the bag size; the preflight must use the same factor as the domain (SPEC §22.4).
        decimal factor = quantityPerPackage ?? item.ConversionFactor;

        if (factor <= 0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidConversionFactor);
        }

        if (factor > MaxDecimal184 || decimal.Round(factor, 4, MidpointRounding.ToEven) != factor)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        if (packageQuantity <= 0m || packageQuantity > MaxDecimal184 || decimal.Round(packageQuantity, 4, MidpointRounding.ToEven) != packageQuantity)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        if (packagePrice <= 0m || packagePrice > MaxDecimal184 || decimal.Round(packagePrice, 4, MidpointRounding.ToEven) != packagePrice)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        if (item.OnHandQuantity < MinSignedDecimal184 || item.OnHandQuantity > MaxDecimal184 || decimal.Round(item.OnHandQuantity, 4, MidpointRounding.ToEven) != item.OnHandQuantity)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        if (item.WeightedAverageCost.HasValue)
        {
            decimal prevWac = item.WeightedAverageCost.Value;
            if (prevWac < 0m || prevWac > MaxDecimal184 || decimal.Round(prevWac, 4, MidpointRounding.ToEven) != prevWac)
            {
                return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
            }
        }

        decimal stockQuantity = packageQuantity * factor;
        if (stockQuantity <= 0m || stockQuantity > MaxDecimal184 || decimal.Round(stockQuantity, 4, MidpointRounding.ToEven) != stockQuantity)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        decimal newOnHand = item.OnHandQuantity + stockQuantity;
        if (newOnHand < MinSignedDecimal184 || newOnHand > MaxDecimal184 || decimal.Round(newOnHand, 4, MidpointRounding.ToEven) != newOnHand)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        decimal unitPrice = packagePrice / factor;
        decimal roundedUnitPrice = Math.Round(unitPrice, 4, MidpointRounding.ToEven);
        if (roundedUnitPrice <= 0m || roundedUnitPrice > MaxDecimal184)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        decimal amount = Math.Round(packageQuantity * packagePrice, 2, MidpointRounding.ToEven);
        if (amount > MaxAmount)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        decimal projectedWac;
        if (item.OnHandQuantity <= 0m || item.WeightedAverageCost == null)
        {
            projectedWac = Math.Round(unitPrice, 4, MidpointRounding.ToEven);
        }
        else
        {
            decimal numerator = (item.OnHandQuantity * item.WeightedAverageCost.Value) + (stockQuantity * unitPrice);
            decimal denominator = item.OnHandQuantity + stockQuantity;
            projectedWac = Math.Round(numerator / denominator, 4, MidpointRounding.ToEven);
        }

        if (projectedWac < 0m || projectedWac > MaxDecimal184)
        {
            return Result.Failure(InventoryItemErrors.ReceiptValueOutOfRange);
        }

        return Result.Success();
    }
}
