using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.InventoryItems.Commands;

// Checks shared by create and update. They run only for a newly selected unit or product: an item keeps a unit or
// product that became inactive after it was chosen (GBR-13).
internal static class InventoryItemReferenceRules
{
    // decimal(18,4): larger values or a fifth decimal place would overflow or be rounded silently by SQL Server.
    public const decimal MaxConversionFactor = 99_999_999_999_999.9999m;

    public static bool IsValidConversionFactor(decimal? value) =>
        value is null || (value.Value > 0m && value.Value <= MaxConversionFactor && decimal.Round(value.Value, 4) == value.Value);

    public static async Task<Result> CheckStockUnitAsync(IUnitRepository units, Guid stockUnitId, CancellationToken ct)
    {
        var unit = await units.GetByIdAsync(stockUnitId, ct);
        if (unit is null)
        {
            return Result.Failure(UnitErrors.NotFound(stockUnitId));
        }

        return unit.Status == MasterDataStatus.Active
            ? Result.Success()
            : Result.Failure(InventoryItemErrors.StockUnitInactive);
    }

    public static async Task<Result> CheckInputProductAsync(
        IInputProductRepository products,
        IInventoryItemRepository items,
        Guid orchardId,
        Guid inputProductId,
        Guid? excludedItemId,
        CancellationToken ct)
    {
        var product = await products.GetByIdAsync(inputProductId, ct);
        if (product is null)
        {
            return Result.Failure(InputProductErrors.NotFound(inputProductId));
        }

        if (product.Status != MasterDataStatus.Active)
        {
            return Result.Failure(InventoryItemErrors.InputProductInactive);
        }

        // The filtered unique index UQ_InventoryItem_Orchard_Product is the real guard; this check gives the same
        // error without a failed write when nobody else is writing.
        var mapped = await items.ExistsForInputProductAsync(orchardId, inputProductId, excludedItemId, ct);
        return mapped ? Result.Failure(InventoryItemErrors.ProductAlreadyMapped) : Result.Success();
    }

    public static async Task<Result> CheckPackageUnitAsync(IUnitRepository units, Guid packageUnitId, CancellationToken ct)
    {
        var unit = await units.GetByIdAsync(packageUnitId, ct);
        if (unit is null)
        {
            return Result.Failure(UnitErrors.NotFound(packageUnitId));
        }

        return unit.Status == MasterDataStatus.Active
            ? Result.Success()
            : Result.Failure(InventoryItemErrors.PackageUnitInactive);
    }

    // Equality runs in SQL with the database collation; there is no unique index, so this is the only guard (SPEC §22.6).
    public static async Task<Result> CheckDuplicateNameAsync(
        IInventoryItemRepository items, Guid orchardId, string itemName, Guid? excludedItemId, CancellationToken ct)
    {
        var exists = await items.ExistsActiveWithNameAsync(
            orchardId, InventoryItem.NormalizeItemName(itemName), excludedItemId, ct);
        return exists ? Result.Failure(InventoryItemErrors.DuplicateName) : Result.Success();
    }
}
