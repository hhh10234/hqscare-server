using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;

internal static class StockAdjustmentRules
{
    public const decimal MaxDecimal184 = 99_999_999_999_999.9999m;
    public const decimal MinSignedDecimal184 = -99_999_999_999_999.9999m;
    public const decimal MaxAmount = 9999999999999999.99m;

    public static Result Validate(InventoryItem item, decimal physicalQuantity)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (physicalQuantity < 0m ||
            physicalQuantity > MaxDecimal184 ||
            decimal.Round(physicalQuantity, 4, MidpointRounding.ToEven) != physicalQuantity)
        {
            return Result.Failure(InventoryItemErrors.AdjustmentValueOutOfRange);
        }

        if (item.OnHandQuantity < MinSignedDecimal184 ||
            item.OnHandQuantity > MaxDecimal184 ||
            decimal.Round(item.OnHandQuantity, 4, MidpointRounding.ToEven) != item.OnHandQuantity)
        {
            return Result.Failure(InventoryItemErrors.AdjustmentValueOutOfRange);
        }

        decimal delta = physicalQuantity - item.OnHandQuantity;
        if (Math.Abs(delta) > MaxDecimal184)
        {
            return Result.Failure(InventoryItemErrors.AdjustmentValueOutOfRange);
        }

        if (delta > 0m && item.WeightedAverageCost is decimal wac)
        {
            if (wac < 0m ||
                wac > MaxDecimal184 ||
                decimal.Round(wac, 4, MidpointRounding.ToEven) != wac)
            {
                return Result.Failure(InventoryItemErrors.AdjustmentValueOutOfRange);
            }

            // Both delta and wac are <= MaxDecimal184 (~1e14), so their product is <= ~1e28, well below decimal.MaxValue (~7.9e28) without overflow.
            if (decimal.Round(delta * wac, 2, MidpointRounding.ToEven) > MaxAmount)
            {
                return Result.Failure(InventoryItemErrors.AdjustmentValueOutOfRange);
            }
        }

        return Result.Success();
    }
}
