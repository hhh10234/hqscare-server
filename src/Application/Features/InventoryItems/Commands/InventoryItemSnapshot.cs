using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InventoryItems.Commands;

// Shape of the ChangeHistory old/new values, shared so Create and Update record the same fields.
internal sealed record InventoryItemSnapshot(
    string ItemType,
    string ItemName,
    Guid StockUnitId,
    Guid? InputProductId,
    string? PurchasePackage,
    Guid? PurchasePackageUnitId,
    decimal ConversionFactor,
    string Status)
{
    public static InventoryItemSnapshot Of(InventoryItem item) => new(
        item.ItemType.ToString(),
        item.ItemName,
        item.StockUnitId,
        item.InputProductId,
        item.PurchasePackage,
        item.PurchasePackageUnitId,
        item.ConversionFactor,
        item.Status.ToString());
}
