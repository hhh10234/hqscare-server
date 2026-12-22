using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InventoryItemErrors
{
    [ErrorMetadata(
        Description = "The purchase receipt price cannot be corrected.",
        Conditions = "The receipt is not a private material purchase, was corrected before, or stock history prevents a cost-only correction.",
        Distinctions = "Quantity adjustments use stock reconciliation.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceiptCorrectionLocked =
        Error.Conflict("InventoryItem.ReceiptCorrectionLocked", "The receipt cannot be revalued without affecting historical stock.");

    [ErrorMetadata(
        Description = "The purchase receipt does not exist.",
        Conditions = "No receipt with the supplied movement identifier belongs to the inventory item.",
        Distinctions = "Separate from an existing receipt that is not eligible for correction.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceiptNotFound =
        Error.NotFound("InventoryItem.ReceiptNotFound", "The stock receipt was not found.");

    public const string NotFoundCode = "InventoryItem.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The inventory item was not found.",
        Conditions = "The requested inventory item ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Inventory item with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Physical stock count cannot be negative.",
        Conditions = "Attempting to record a stock adjustment with a negative physical count.",
        Distinctions = "Enforces UC-071:902 inventory stock adjustment rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NegativePhysicalCount =
        Error.Validation("InventoryItem.NegativePhysicalCount", "Physical stock count cannot be negative.");

    [ErrorMetadata(
        Description = "Adjustment reason is required.",
        Conditions = "Attempting to record a stock adjustment without providing a mandatory reason.",
        Distinctions = "Enforces GBR-95 mandatory reason rule for stock adjustments.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentReasonRequired =
        Error.Validation("InventoryItem.AdjustmentReasonRequired", "Reason is mandatory when recording stock adjustment.");

    [ErrorMetadata(
        Description = "Stock unit cannot be changed after movements.",
        Conditions = "Attempting to modify stock unit of an inventory item that already has recorded movements.",
        Distinctions = "Enforces UC-068:866 unit immutability rule.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UnitCannotBeChanged =
        Error.Conflict("InventoryItem.UnitCannotBeChanged", "Stock unit cannot be modified after inventory movements have been recorded.");

    [ErrorMetadata(
        Description = "Insufficient source pool quantity.",
        Conditions = "Attempting to transition tool status when the source pool does not have sufficient quantity.",
        Distinctions = "Enforces tool pool sufficiency invariant per GBR-98 and UC-072.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InsufficientSourcePool =
        Error.Validation("InventoryItem.InsufficientSourcePool", "Source status pool does not have sufficient quantity for the requested transition.");

    [ErrorMetadata(
        Description = "Invalid tool quantity.",
        Conditions = "Attempting to purchase or transition tool with non-positive integer quantity.",
        Distinctions = "Enforces UC-070:890 and UC-072:914 positive integer rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidToolQuantity =
        Error.Validation("InventoryItem.InvalidToolQuantity", "Tool transaction quantity must be a positive integer.");

    [ErrorMetadata(
        Description = "Invalid receipt quantity or price.",
        Conditions = "Attempting to record a stock receipt with package quantity or package price less than or equal to zero.",
        Distinctions = "Enforces UC-069:878 positive quantity and price rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidReceiptPrice =
        Error.Validation("InventoryItem.InvalidReceiptPrice", "Package quantity and package price must be greater than zero.");

    [ErrorMetadata(
        Description = "Invalid conversion factor.",
        Conditions = "Attempting to create a consumable material with conversion factor less than or equal to zero.",
        Distinctions = "Enforces GBR-84 conversion factor positivity rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidConversionFactor =
        Error.Validation("InventoryItem.InvalidConversionFactor", "Conversion factor must be greater than zero.");

    [ErrorMetadata(
        Description = "Inventory item name is required.",
        Conditions = "Attempting to create an inventory item with an empty or whitespace name.",
        Distinctions = "Enforces mandatory item name per UC-068.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ItemNameRequired =
        Error.Validation("InventoryItem.ItemNameRequired", "Inventory item name cannot be empty.");

    [ErrorMetadata(
        Description = "Inventory item is already retired.",
        Conditions = "Attempting to retire an inventory item that is already in Retired status.",
        Distinctions = "Lifecycle state transition conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyRetired =
        Error.Conflict("InventoryItem.AlreadyRetired", "The inventory item is already retired.");

    [ErrorMetadata(
        Description = "Operation is not supported for this inventory item type.",
        Conditions = "Attempting to perform a material operation on a tool or a tool operation on a material.",
        Distinctions = "Enforces strict boundary between ConsumableMaterial and ReusableTool per GBR-82.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidItemType =
        Error.Validation("InventoryItem.InvalidItemType", "The requested operation is not supported for this inventory item type.");

    [ErrorMetadata(
        Description = "Invalid tool status transition.",
        Conditions = "Attempting to transition tool status using an unsupported edge or invalid status.",
        Distinctions = "Enforces approved tool status transition matrix per GBR-98 and UC-072.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidTransition =
        Error.Validation("InventoryItem.InvalidTransition", "The requested tool status transition is not supported.");

    [ErrorMetadata(
        Description = "Invalid tool purchase price.",
        Conditions = "Attempting to record a tool purchase without a price or with a negative price.",
        Distinctions = "Enforces non-negative mandatory price for tool purchase per UC-070.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidToolPrice =
        Error.Validation("InventoryItem.InvalidToolPrice", "Tool purchase unit price is mandatory and must be non-negative.");

    [ErrorMetadata(
        Description = "Inventory item is already active.",
        Conditions = "Attempting to reactivate an inventory item that is already in Active status.",
        Distinctions = "Lifecycle state transition conflict; the counterpart of InventoryItem.AlreadyRetired.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("InventoryItem.AlreadyActive", "The inventory item is already active.");

    [ErrorMetadata(
        Description = "Retired inventory item cannot be modified.",
        Conditions = "Attempting to change the definition of an inventory item in Retired status.",
        Distinctions = "Reactivate the item first; retiring keeps its movements and history (GBR-13).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ItemRetired =
        Error.Conflict("InventoryItem.ItemRetired", "The inventory item is retired and cannot be modified.");

    [ErrorMetadata(
        Description = "Shared product is already mapped to another item of the orchard.",
        Conditions = "Creating or updating an item with a shared input product that another item of the same orchard (active or retired) already maps, including a concurrent write rejected by UQ_InventoryItem_Orchard_Product.",
        Distinctions = "Enforces one inventory item per shared product per orchard (GBR-83); reactivate the retired item instead of mapping again.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ProductAlreadyMapped =
        Error.Conflict("InventoryItem.ProductAlreadyMapped", "The shared input product is already mapped to another inventory item of this orchard.");

    [ErrorMetadata(
        Description = "Shared product is inactive and cannot be newly mapped.",
        Conditions = "Creating an item mapped to an inactive shared input product, or changing an item's mapping to one.",
        Distinctions = "Items mapped before the product was retired keep their mapping (GBR-13).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InputProductInactive =
        Error.Conflict("InventoryItem.InputProductInactive", "The shared input product is inactive and cannot be mapped.");

    public const string StockUnitInactiveCode = "InventoryItem.StockUnitInactive";

    [ErrorMetadata(StockUnitInactiveCode,
        Description = "Stock unit is inactive and cannot be newly selected.",
        Conditions = "Creating an item with an inactive stock unit, or changing an item's stock unit to one.",
        Distinctions = "Items that already use the unit keep it.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StockUnitInactive =
        Error.Conflict(StockUnitInactiveCode, "The stock unit is inactive and cannot be selected.");

    [ErrorMetadata(
        Description = "Derived stock receipt quantity, price, or cost is out of range.",
        Conditions = "Derived stock quantity, unit price, total amount, or weighted average cost exceeds storage bounds or precision limits.",
        Distinctions = "Guards against decimal overflow and precision loss before mutating domain state.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceiptValueOutOfRange =
        Error.Validation("InventoryItem.ReceiptValueOutOfRange", "Derived stock receipt quantity, price, or cost exceeds supported range or precision.");

    [ErrorMetadata(
        Description = "Derived tool purchase quantity, price, or amount is out of range.",
        Conditions = "Derived available quantity, unit price, or storage precision exceeds bounds, or amount preservation fails before mutation.",
        Distinctions = "Guards against decimal overflow and precision loss before mutating domain state for tool purchases.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ToolPurchaseValueOutOfRange =
        Error.Validation("InventoryItem.ToolPurchaseValueOutOfRange", "Derived tool purchase quantity, price, or amount exceeds supported range or precision.");

    [ErrorMetadata(
        Description = "Derived stock adjustment quantity or amount is out of range.",
        Conditions = "Current on-hand quantity, adjustment delta, weighted average cost, or valued amount exceeds storage bounds or precision limits.",
        Distinctions = "Guards against decimal overflow and precision loss before mutating domain state for stock adjustments.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentValueOutOfRange =
        Error.Validation("InventoryItem.AdjustmentValueOutOfRange", "Derived stock adjustment quantity or amount exceeds supported range or precision.");

    [ErrorMetadata(
        Description = "Physical count equals the recorded on-hand quantity.",
        Conditions = "physicalQuantity equals the current OnHandQuantity, so the adjustment would not change stock.",
        Distinctions = "Stock adjustments must change on-hand quantity; matching counts are not recorded.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentNoChange =
        Error.Validation("InventoryItem.AdjustmentNoChange", "Physical count equals the recorded on-hand quantity; no adjustment is needed.");

    [ErrorMetadata(
        Description = "Tool status pool quantity is out of range.",
        Conditions = "The current source or destination pool is negative, exceeds 99999999999999.9999, or has more than four decimal places, or the destination pool plus the moved quantity exceeds 99999999999999.9999.",
        Distinctions = "Guards against decimal overflow before mutating tool status pools; an insufficient source pool is reported as InventoryItem.InsufficientSourcePool instead.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ToolStatusValueOutOfRange =
        Error.Validation("InventoryItem.ToolStatusValueOutOfRange", "Tool status pool quantity exceeds supported range or precision.");

    [ErrorMetadata(
        Description = "Purchase package size is invalid.",
        Conditions = "Only one of package unit and quantity per package was supplied, or the package unit equals the stock unit while the quantity per package is not 1.",
        Distinctions = "Distinct from InventoryItem.InvalidConversionFactor, which covers a factor that is not greater than zero (SPEC §22.2, §22.4).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidPackageSize =
        Error.Validation("InventoryItem.InvalidPackageSize", "Package unit and quantity per package must be sent together, and a package unit equal to the stock unit must hold exactly 1.");

    [ErrorMetadata(
        Description = "Conversion factor is locked.",
        Conditions = "The item already has at least one Receipt movement and the requested default conversion factor differs from the stored one.",
        Distinctions = "The package size of each receipt can still differ (SPEC §22.3); the default package unit can still change.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ConversionFactorLocked =
        Error.Conflict("InventoryItem.ConversionFactorLocked", "The default conversion factor cannot change after the first stock receipt.");

    [ErrorMetadata(
        Description = "Purchase package unit is inactive.",
        Conditions = "A newly selected purchase package unit (item default or receipt package unit) exists but is not Active.",
        Distinctions = "A missing unit returns Unit.NotFound; an item keeps a package unit that became inactive after it was chosen (GBR-13).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PackageUnitInactive =
        Error.Conflict("InventoryItem.PackageUnitInactive", "The selected purchase package unit is inactive.");

    [ErrorMetadata(
        Description = "Inventory item name is already used.",
        Conditions = "Another Active inventory item of the same orchard has the same normalized name (case-insensitive by database collation).",
        Distinctions = "Retired items do not block the name (SPEC §22.6).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DuplicateName =
        Error.Conflict("InventoryItem.DuplicateName", "Another active inventory item in this orchard already has this name.");
}
