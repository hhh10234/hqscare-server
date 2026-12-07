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
        Description = "Inventory item identifier is required.",
        Conditions = "The inventory item ID is Guid.Empty.",
        Distinctions = "Field-level validation error for target inventory item identifier.")]
    public const string ItemIdRequired = "InventoryItem.ItemId.Required";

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
        Description = "Conversion factor precision is invalid.",
        Conditions = "Conversion factor has more than 4 meaningful decimal digits.",
        Distinctions = "Field-level validation error to prevent silent rounding and truncation into 0.")]
    public const string ConversionFactorPrecisionInvalid = "InventoryItem.ConversionFactor.PrecisionInvalid";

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
        Description = "Sort field is invalid.",
        Conditions = "sortBy is outside ItemName, ItemType, Status, OnHandQuantity and AvailableQuantity.",
        Distinctions = "Unparsable query text is reported by Common.InvalidInputType during model binding, not by this code.")]
    public const string SortByInvalidValue = "InventoryItem.SortBy.InvalidValue";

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

    [ValidationCodeMetadata(
        Description = "Purchase timestamp is required.",
        Conditions = "purchasedAt is missing or null.",
        Distinctions = "Must be a valid timestamp in UTC; cannot be in the future.")]
    public const string PurchasedAtRequired = "InventoryItem.PurchasedAt.Required";

    [ValidationCodeMetadata(
        Description = "Purchase timestamp is out of range.",
        Conditions = "purchasedAt is DateTimeOffset.MinValue in UTC or later than current system time.",
        Distinctions = "Historical purchases are permitted; future timestamps are rejected.")]
    public const string PurchasedAtOutOfRange = "InventoryItem.PurchasedAt.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Quantity is required.",
        Conditions = "quantity is missing or null.",
        Distinctions = "Quantity must be a positive integer.")]
    public const string QuantityRequired = "InventoryItem.Quantity.Required";

    [ValidationCodeMetadata(
        Description = "Quantity is out of range.",
        Conditions = "quantity is not greater than zero or exceeds Int32.MaxValue.",
        Distinctions = "Must be a positive integer within 1 to 2147483647.")]
    public const string QuantityOutOfRange = "InventoryItem.Quantity.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Amount is required.",
        Conditions = "amount is missing or null.",
        Distinctions = "Amount is mandatory; zero is permitted.")]
    public const string AmountRequired = "InventoryItem.Amount.Required";

    [ValidationCodeMetadata(
        Description = "Amount is out of range.",
        Conditions = "amount is negative, exceeds 9999999999999999.99, or has more than two decimal places.",
        Distinctions = "Must be non-negative with up to two decimal places within decimal(18,2) bounds.")]
    public const string AmountOutOfRange = "InventoryItem.Amount.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Physical quantity is required.",
        Conditions = "physicalQuantity is missing or null.",
        Distinctions = "Zero is a valid count.")]
    public const string PhysicalQuantityRequired = "InventoryItem.PhysicalQuantity.Required";

    [ValidationCodeMetadata(
        Description = "Physical quantity is out of range.",
        Conditions = "physicalQuantity is negative, exceeds 99999999999999.9999, or has more than four decimal places.",
        Distinctions = "Must be within decimal(18,4) bounds; trailing zeros are permitted.")]
    public const string PhysicalQuantityOutOfRange = "InventoryItem.PhysicalQuantity.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Adjustment reason is required.",
        Conditions = "reason is missing or null.",
        Distinctions = "Every stock adjustment must have a reason.")]
    public const string ReasonRequired = "InventoryItem.Reason.Required";

    [ValidationCodeMetadata(
        Description = "Adjustment reason is not a supported value.",
        Conditions = "reason is not a defined StockAdjustmentReason value.",
        Distinctions = "Allowed: CountDifference, Spoilage, Damaged, Lost, UnrecordedPriorUsage, DataEntryCorrection, Other.")]
    public const string ReasonInvalidValue = "InventoryItem.Reason.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Note is required when the adjustment reason is Other.",
        Conditions = "reason is Other and note is missing, empty, or whitespace.",
        Distinctions = "Other reasons must be explained; other reasons accept an optional note.")]
    public const string NoteRequiredForOtherReason = "InventoryItem.Note.RequiredForOtherReason";

    [ValidationCodeMetadata(
        Description = "Source tool status is required.",
        Conditions = "fromStatus is missing or null.",
        Distinctions = "Allowed: Available, Damaged, Lost, Retired.")]
    public const string FromStatusRequired = "InventoryItem.FromStatus.Required";

    [ValidationCodeMetadata(
        Description = "Source tool status is not a supported value.",
        Conditions = "fromStatus is not a defined ToolStatusTransitionPool value.",
        Distinctions = "Reserved is changed only by care task reservations and is not accepted.")]
    public const string FromStatusInvalidValue = "InventoryItem.FromStatus.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Destination tool status is required.",
        Conditions = "toStatus is missing or null.",
        Distinctions = "Allowed: Available, Damaged, Lost, Retired.")]
    public const string ToStatusRequired = "InventoryItem.ToStatus.Required";

    [ValidationCodeMetadata(
        Description = "Destination tool status is not a supported value.",
        Conditions = "toStatus is not a defined ToolStatusTransitionPool value.",
        Distinctions = "Whether the pair is an allowed transition is checked by the domain (InventoryItem.InvalidTransition).")]
    public const string ToStatusInvalidValue = "InventoryItem.ToStatus.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Period start date is outside the supported range.",
        Conditions = "fromDate is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "The date is a Vietnam calendar day; a malformed date is reported as Common.InvalidInputType instead.")]
    public const string FromDateOutOfRange = "InventoryItem.FromDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Period end date is outside the supported range.",
        Conditions = "toDate is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "The date is a Vietnam calendar day; a malformed date is reported as Common.InvalidInputType instead.")]
    public const string ToDateOutOfRange = "InventoryItem.ToDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Period end date is before the start date.",
        Conditions = "Both fromDate and toDate are supplied within the supported range and toDate is earlier than fromDate.",
        Distinctions = "Equal dates are valid and select a single day.")]
    public const string ToDateBeforeFromDate = "InventoryItem.ToDate.BeforeFromDate";

    [ValidationCodeMetadata(
        Description = "Purchase package unit identifier is invalid.",
        Conditions = "purchasePackageUnitId is provided as an empty GUID.",
        Distinctions = "Omit or send null when the material is bought in its stock unit.")]
    public const string PurchasePackageUnitIdInvalidValue = "InventoryItem.PurchasePackageUnitId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Conversion factor requires a purchase package unit.",
        Conditions = "No purchase package unit is supplied while conversionFactor is supplied and not equal to 1.",
        Distinctions = "Without a package unit the material is bought in its stock unit, so the factor must be 1.")]
    public const string ConversionFactorRequiresPackageUnit = "InventoryItem.ConversionFactor.RequiresPackageUnit";

    [ValidationCodeMetadata(
        Description = "Package unit identifier is invalid.",
        Conditions = "packageUnitId is provided as an empty GUID on a stock receipt.",
        Distinctions = "Omit both package fields to use the item's default package.")]
    public const string PackageUnitIdInvalidValue = "InventoryItem.PackageUnitId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Package unit identifier is required.",
        Conditions = "quantityPerPackage is supplied on a stock receipt without packageUnitId.",
        Distinctions = "Send both package fields or neither.")]
    public const string PackageUnitIdRequired = "InventoryItem.PackageUnitId.Required";

    [ValidationCodeMetadata(
        Description = "Quantity per package is required.",
        Conditions = "packageUnitId is supplied on a stock receipt without quantityPerPackage.",
        Distinctions = "Send both package fields or neither.")]
    public const string QuantityPerPackageRequired = "InventoryItem.QuantityPerPackage.Required";

    [ValidationCodeMetadata(
        Description = "Quantity per package is out of range.",
        Conditions = "Not greater than zero, greater than 99999999999999.9999, or more than four decimal places.",
        Distinctions = "Stock units contained in one package of this receipt, within decimal(18,4) bounds.")]
    public const string QuantityPerPackageOutOfRange = "InventoryItem.QuantityPerPackage.OutOfRange";
}
