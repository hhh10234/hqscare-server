namespace HQSCare.Application.Common.Validation;

public static class InventoryItemValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The orchard ID is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard identifier.")]
    public const string OrchardIdRequired = "InventoryItem.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Inventory item identifier is required.",
        Conditions = "The inventory item ID is Guid.Empty.",
        Distinctions = "Field-level validation error for target inventory item identifier.")]
    public const string ItemIdRequired = "InventoryItem.ItemId.Required";

    [ValidationCodeMetadata(
        Description = "Item name is required.",
        Conditions = "Item name is missing, empty, or whitespace.",
        Distinctions = "Field-level validation error for inventory item name.")]
    public const string ItemNameRequired = "InventoryItem.ItemName.Required";

    [ValidationCodeMetadata(
        Description = "Item name exceeds maximum length.",
        Conditions = "Item name length exceeds 150 characters.",
        Distinctions = "Field-level validation error for maximum item name length.")]
    public const string ItemNameTooLong = "InventoryItem.ItemName.TooLong";

    [ValidationCodeMetadata(
        Description = "Stock unit identifier is required.",
        Conditions = "The stock unit ID is Guid.Empty.",
        Distinctions = "Field-level validation error for master unit reference.")]
    public const string StockUnitIdRequired = "InventoryItem.StockUnitId.Required";

    [ValidationCodeMetadata(
        Description = "Conversion factor is required.",
        Conditions = "Conversion factor is explicitly null in material request.",
        Distinctions = "Field-level validation error for explicit null conversion factor.")]
    public const string ConversionFactorRequired = "InventoryItem.ConversionFactor.Required";

    [ValidationCodeMetadata(
        Description = "Conversion factor must be positive.",
        Conditions = "Conversion factor is less than or equal to zero.",
        Distinctions = "Field-level validation error for conversion factor lower bound.")]
    public const string ConversionFactorPositive = "InventoryItem.ConversionFactor.Positive";

    [ValidationCodeMetadata(
        Description = "Conversion factor exceeds maximum range.",
        Conditions = "Conversion factor exceeds 99999999999999.9999.",
        Distinctions = "Field-level validation error for decimal(18,4) upper bound before SQL.")]
    public const string ConversionFactorOutOfRange = "InventoryItem.ConversionFactor.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Conversion factor precision is invalid.",
        Conditions = "Conversion factor has more than 4 meaningful decimal digits.",
        Distinctions = "Field-level validation error to prevent silent rounding and truncation into 0.")]
    public const string ConversionFactorPrecisionInvalid = "InventoryItem.ConversionFactor.PrecisionInvalid";

    [ValidationCodeMetadata(
        Description = "Purchase package exceeds maximum length.",
        Conditions = "Purchase package length exceeds 100 characters.",
        Distinctions = "Field-level validation error for maximum purchase package length.")]
    public const string PurchasePackageTooLong = "InventoryItem.PurchasePackage.TooLong";

    [ValidationCodeMetadata(
        Description = "Page number is out of range.",
        Conditions = "Page number is less than 1.",
        Distinctions = "Field-level validation error for pagination page number.")]
    public const string PageNumberOutOfRange = "InventoryItem.PageNumber.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Page size is out of range.",
        Conditions = "Page size is less than 1 or greater than 100.",
        Distinctions = "Field-level validation error for pagination page size.")]
    public const string PageSizeOutOfRange = "InventoryItem.PageSize.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Search term exceeds maximum length.",
        Conditions = "Search term length exceeds 100 characters.",
        Distinctions = "Field-level validation error for search term.")]
    public const string SearchTermTooLong = "InventoryItem.SearchTerm.TooLong";

    [ValidationCodeMetadata(
        Description = "Item type filter is invalid.",
        Conditions = "Item type value is not a valid InventoryItemType enum value.",
        Distinctions = "Field-level validation error for item type filter.")]
    public const string ItemTypeInvalidValue = "InventoryItem.ItemType.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Status filter is invalid.",
        Conditions = "Status value is not a valid InventoryItemStatus enum value.",
        Distinctions = "Field-level validation error for status filter.")]
    public const string StatusInvalidValue = "InventoryItem.Status.InvalidValue";
}
