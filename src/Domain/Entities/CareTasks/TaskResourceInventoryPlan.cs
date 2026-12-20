using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

internal static class TaskResourceInventoryPlan
{
    internal static Result Validate(InventoryItem item, decimal planned, decimal own)
    {
        if (planned <= 0m || own < 0m || own > planned)
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        if (item.ItemType == InventoryItemType.ConsumableMaterial)
        {
            return item.ReservedQuantity >= own
                ? Result.Success()
                : Result.Failure(CareTaskErrors.InsufficientMaterialReservation);
        }

        if (item.ItemType != InventoryItemType.ReusableTool)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (!IsWhole(planned) || !IsWhole(own) || !IsWhole(item.AvailableQuantity) ||
            !IsWhole(item.ReservedQuantity) || !IsWhole(item.DamagedQuantity) ||
            !IsWhole(item.LostQuantity) || !IsWhole(item.RetiredQuantity))
        {
            return Result.Failure(CareTaskErrors.InvalidResourceQuantity);
        }

        return item.ReservedQuantity >= own
            ? Result.Success()
            : Result.Failure(InventoryItemErrors.InsufficientSourcePool);
    }

    internal static bool IsWhole(decimal quantity) => quantity >= 0m && quantity % 1m == 0m;

    internal static void RequireSuccess(Result result)
    {
        // All expected failures must have been excluded before the apply phase starts.
        if (result.IsFailure)
        {
            throw new InvalidOperationException("A prevalidated inventory operation failed.");
        }
    }

    internal static void MoveTool(InventoryItem item, ToolStatus from, ToolStatus to, decimal quantity, DateTimeOffset at)
    {
        // Preserve decimal quantities above Int32.MaxValue without truncation or a new business limit.
        while (quantity > 0m)
        {
            int chunk = checked((int)Math.Min(quantity, int.MaxValue));
            RequireSuccess(item.UpdateToolStatus(from, to, chunk, at, "Care task reservation reconciliation"));
            quantity -= chunk;
        }
    }

    internal static void Release(InventoryItem item, decimal own, DateTimeOffset at)
    {
        if (own == 0m)
        {
            return;
        }

        if (item.ItemType == InventoryItemType.ReusableTool)
        {
            MoveTool(item, ToolStatus.Reserved, ToolStatus.Available, own, at);
        }
        else
        {
            RequireSuccess(item.ReleaseMaterial(own));
        }
    }
}
