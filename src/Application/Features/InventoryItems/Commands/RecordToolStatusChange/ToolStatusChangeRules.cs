using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;

internal static class ToolStatusChangeRules
{
    public const decimal MaxDecimal184 = 99_999_999_999_999.9999m;

    public static Result Validate(InventoryItem item, ToolStatus fromStatus, ToolStatus toStatus, int quantity)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (quantity <= 0)
        {
            return Result.Failure(InventoryItemErrors.InvalidToolQuantity);
        }

        var source = GetPool(item, fromStatus);
        var destination = GetPool(item, toStatus);

        if (!IsStorable(source) || !IsStorable(destination))
        {
            return Result.Failure(InventoryItemErrors.ToolStatusValueOutOfRange);
        }

        if (destination + quantity > MaxDecimal184)
        {
            return Result.Failure(InventoryItemErrors.ToolStatusValueOutOfRange);
        }

        return Result.Success();
    }

    private static decimal GetPool(InventoryItem item, ToolStatus status) => status switch
    {
        ToolStatus.Available => item.AvailableQuantity,
        ToolStatus.Damaged => item.DamagedQuantity,
        ToolStatus.Lost => item.LostQuantity,
        ToolStatus.Retired => item.RetiredQuantity,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported tool status pool.")
    };

    private static bool IsStorable(decimal value) =>
        value >= 0m && value <= MaxDecimal184 && decimal.Round(value, 4, MidpointRounding.ToEven) == value;
}
