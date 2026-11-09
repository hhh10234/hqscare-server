namespace HQSCare.Application.Common.Validation;

public static class InventoryItemValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is an empty GUID.",
        Distinctions = "The route orchard identifier is an empty GUID.")]
    public const string OrchardIdRequired = "InventoryItem.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Inventory item identifier is required.",
        Conditions = "The route item identifier is an empty GUID.",
        Distinctions = "This is the target record identifier, not the actor.")]
    public const string IdRequired = "InventoryItem.Id.Required";

    [ValidationCodeMetadata(
        Description = "Item type is required.",
        Conditions = "itemType is missing or null when creating an item.",
        Distinctions = "Item type is immutable once created.")]
    public const string ItemTypeRequired = "InventoryItem.ItemType.Required";

    [ValidationCodeMetadata(
        Description = "Item type is invalid.",
        Conditions = "itemType (body or list filter) is outside ConsumableMaterial and ReusableTool.",
        Distinctions = "Tool-specific restrictions (product mapping, purchase package, conversion factor) are reported by the business code InventoryItem.InvalidItemType, not by this code.")]
    public const string ItemTypeInvalidValue = "InventoryItem.ItemType.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Item name is required.",
        Conditions = "Missing, empty, or whitespace.",
        Distinctions = "Item name cannot be empty.")]
    public const string ItemNameRequired = "InventoryItem.ItemName.Required";

    [ValidationCodeMetadata(
        Description = "Item name exceeds maximum length.",
        Conditions = "Trimmed value exceeds 150 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string ItemNameTooLong = "InventoryItem.ItemName.TooLong";

    [ValidationCodeMetadata(
        Description = "Stock unit identifier is required.",
        Conditions = "stockUnitId is missing or an empty GUID.",
        Distinctions = "Unit existence and active status are verified by the command handler.")]
    public const string StockUnitIdRequired = "InventoryItem.StockUnitId.Required";

    [ValidationCodeMetadata(
        Description = "Input product identifier is invalid.",
        Conditions = "inputProductId is provided as an empty GUID (omit or send null for a local item).",
        Distinctions = "Omit or send null for a local item.")]
    public const string InputProductIdInvalidValue = "InventoryItem.InputProductId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Purchase package exceeds maximum length.",
        Conditions = "Trimmed value exceeds 100 characters; optional.",
        Distinctions = "Purchase package is optional; whitespace becomes null.")]
    public const string PurchasePackageTooLong = "InventoryItem.PurchasePackage.TooLong";

    [ValidationCodeMetadata(
        Description = "Conversion factor is out of range.",
        Conditions = "Not greater than zero, greater than 99999999999999.9999, or more than four decimal places.",
        Distinctions = "Must be positive with up to 4 decimal places within decimal(18,4) bounds.")]
    public const string ConversionFactorOutOfRange = "InventoryItem.ConversionFactor.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "The original version is missing, null, or empty.",
        Distinctions = "Stale versions return a concurrency conflict instead.")]
    public const string RowVersionRequired = "InventoryItem.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid length.",
        Conditions = "The decoded version does not contain exactly eight bytes.",
        Distinctions = "Malformed base64 is handled by model binding.")]
    public const string RowVersionInvalidFormat = "InventoryItem.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Active status is required.",
        Conditions = "The isActive field is missing or null.",
        Distinctions = "False requests retirement and true requests activation.")]
    public const string IsActiveRequired = "InventoryItem.IsActive.Required";

    [ValidationCodeMetadata(
        Description = "Status is invalid.",
        Conditions = "The optional status filter is outside Active and Retired.",
        Distinctions = "Null means no status filter.")]
    public const string StatusInvalidValue = "InventoryItem.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Receipt timestamp is required.",
        Conditions = "receivedAt is missing or null.",
        Distinctions = "Must be a valid timestamp in UTC; cannot be in the future.")]
    public const string ReceivedAtRequired = "InventoryItem.ReceivedAt.Required";

    [ValidationCodeMetadata(
        Description = "Receipt timestamp is out of range.",
        Conditions = "receivedAt is DateTimeOffset.MinValue in UTC or later than current system time.",
        Distinctions = "Historical receipts are permitted; future timestamps are rejected.")]
    public const string ReceivedAtOutOfRange = "InventoryItem.ReceivedAt.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Package quantity is required.",
        Conditions = "packageQuantity is missing or null.",
        Distinctions = "Must be positive and within decimal(18,4) bounds.")]
    public const string PackageQuantityRequired = "InventoryItem.PackageQuantity.Required";

    [ValidationCodeMetadata(
        Description = "Package quantity is out of range.",
        Conditions = "packageQuantity is not greater than zero, exceeds 99999999999999.9999, or has more than four decimal places.",
        Distinctions = "Must be positive with up to four decimal places.")]
    public const string PackageQuantityOutOfRange = "InventoryItem.PackageQuantity.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Package price is required.",
        Conditions = "packagePrice is missing or null.",
        Distinctions = "Must be positive and within decimal(18,4) bounds.")]
    public const string PackagePriceRequired = "InventoryItem.PackagePrice.Required";

    [ValidationCodeMetadata(
        Description = "Package price is out of range.",
        Conditions = "packagePrice is not greater than zero, exceeds 99999999999999.9999, or has more than four decimal places.",
        Distinctions = "Must be positive with up to four decimal places.")]
    public const string PackagePriceOutOfRange = "InventoryItem.PackagePrice.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Movement source type is required.",
        Conditions = "sourceType is missing or null.",
        Distinctions = "Only PrivatePurchase is supported for manual material stock receipts.")]
    public const string SourceTypeRequired = "InventoryItem.SourceType.Required";

    [ValidationCodeMetadata(
        Description = "Movement source type is invalid.",
        Conditions = "sourceType is not MovementSourceType.PrivatePurchase or is an undefined enum value.",
        Distinctions = "Cooperative handover must be recorded through its dedicated workflow.")]
    public const string SourceTypeInvalidValue = "InventoryItem.SourceType.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Note exceeds maximum length.",
        Conditions = "Trimmed note exceeds 500 characters.",
        Distinctions = "Note is optional; whitespace is permitted.")]
    public const string NoteTooLong = "InventoryItem.Note.TooLong";
}
