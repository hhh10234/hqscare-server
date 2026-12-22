using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputProducts.Validation;

public static class InputProductValidationCodes
{
    [ValidationCodeMetadata(
        Description = "A link cannot be null.",
        Conditions = "An array contains a null item.",
        Distinctions = "An empty array is allowed.")]
    public const string UnitLinksNullItem = "InputProduct.UnitLinks.NullItem";

    [ValidationCodeMetadata(
        Description = "Each linked identifier must be unique.",
        Conditions = "Multiple items reference the same target.",
        Distinctions = "Role differences do not allow duplicate targets.")]
    public const string UnitLinksDuplicate = "InputProduct.UnitLinks.Duplicate";

    [ValidationCodeMetadata(
        Description = "A linked identifier is required.",
        Conditions = "The target identifier is missing or empty.",
        Distinctions = "The target must identify a catalog record.")]
    public const string UnitIdRequired = "InputProduct.UnitId.Required";

    [ValidationCodeMetadata(
        Description = "IsStockUnit is required.",
        Conditions = "The IsStockUnit flag is missing or null.",
        Distinctions = "False is a valid explicit value.")]
    public const string IsStockUnitRequired = "InputProduct.IsStockUnit.Required";

    [ValidationCodeMetadata(
        Description = "IsPurchaseUnit is required.",
        Conditions = "The IsPurchaseUnit flag is missing or null.",
        Distinctions = "False is a valid explicit value.")]
    public const string IsPurchaseUnitRequired = "InputProduct.IsPurchaseUnit.Required";

    [ValidationCodeMetadata(
        Description = "IsDefaultPurchase is required.",
        Conditions = "The IsDefaultPurchase flag is missing or null.",
        Distinctions = "False is a valid explicit value.")]
    public const string IsDefaultPurchaseRequired = "InputProduct.IsDefaultPurchase.Required";

    [ValidationCodeMetadata(
        Description = "Product name is required.",
        Conditions = "Product name is missing, empty, or whitespace.",
        Distinctions = "Product name and manufacturer combination uniqueness is checked by the command handler.")]
    public const string ProductNameRequired = "InputProduct.ProductName.Required";

    [ValidationCodeMetadata(
        Description = "Product name exceeds the maximum length.",
        Conditions = "Trimmed product name exceeds 150 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string ProductNameTooLong = "InputProduct.ProductName.TooLong";

    [ValidationCodeMetadata(
        Description = "Category is required.",
        Conditions = "Category is missing, empty, or whitespace.",
        Distinctions = "Category is entered manually by the representative.")]
    public const string CategoryRequired = "InputProduct.Category.Required";

    [ValidationCodeMetadata(
        Description = "Category exceeds the maximum length.",
        Conditions = "Trimmed category exceeds 50 characters (also used by the list category filter).",
        Distinctions = "Also used by the list category filter.")]
    public const string CategoryTooLong = "InputProduct.Category.TooLong";

    [ValidationCodeMetadata(
        Description = "Purchase package is required.",
        Conditions = "Purchase package is missing, empty, or whitespace.",
        Distinctions = "Purchase package specification is required.")]
    public const string PurchasePackageRequired = "InputProduct.PurchasePackage.Required";

    [ValidationCodeMetadata(
        Description = "Purchase package exceeds the maximum length.",
        Conditions = "Trimmed purchase package exceeds 100 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string PurchasePackageTooLong = "InputProduct.PurchasePackage.TooLong";

    [ValidationCodeMetadata(
        Description = "Brand exceeds the maximum length.",
        Conditions = "Trimmed brand exceeds 100 characters; brand is optional.",
        Distinctions = "Brand is optional; whitespace becomes null.")]
    public const string BrandTooLong = "InputProduct.Brand.TooLong";

    [ValidationCodeMetadata(
        Description = "Manufacturer exceeds the maximum length.",
        Conditions = "Trimmed manufacturer exceeds 150 characters; manufacturer is optional.",
        Distinctions = "Manufacturer is optional; whitespace becomes null.")]
    public const string ManufacturerTooLong = "InputProduct.Manufacturer.TooLong";

    [ValidationCodeMetadata(
        Description = "Active ingredient exceeds the maximum length.",
        Conditions = "Trimmed active ingredient exceeds 250 characters; optional.",
        Distinctions = "Active ingredient is optional; whitespace becomes null.")]
    public const string ActiveIngredientTooLong = "InputProduct.ActiveIngredient.TooLong";

    [ValidationCodeMetadata(
        Description = "Input product identifier is required.",
        Conditions = "The route identifier is an empty GUID.",
        Distinctions = "This is the target record identifier, not the actor.")]
    public const string IdRequired = "InputProduct.Id.Required";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "The original version is missing, null, or empty.",
        Distinctions = "Stale versions return a concurrency conflict instead.")]
    public const string RowVersionRequired = "InputProduct.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid length.",
        Conditions = "The decoded version does not contain exactly eight bytes.",
        Distinctions = "Malformed base64 is handled by model binding.")]
    public const string RowVersionInvalidFormat = "InputProduct.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Active status is required.",
        Conditions = "The isActive field is missing or null.",
        Distinctions = "False requests retirement and true requests activation.")]
    public const string IsActiveRequired = "InputProduct.IsActive.Required";

    [ValidationCodeMetadata(
        Description = "Status is invalid.",
        Conditions = "The optional status filter is outside Active and Inactive.",
        Distinctions = "Null means no status filter.")]
    public const string StatusInvalidValue = "InputProduct.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Registration code exceeds the maximum length.",
        Conditions = "Trimmed registration code exceeds 100 characters.",
        Distinctions = "Optional MARD/CPVR registration number length cap.")]
    public const string RegistrationCodeTooLong = "InputProduct.RegistrationCode.TooLong";

    [ValidationCodeMetadata(
        Description = "VietGAP permitted status is invalid.",
        Conditions = "Supplied VietGAP permitted status is outside Permitted, Restricted, and Prohibited.",
        Distinctions = "Enum validity check per TCVN 11892-1:2017.")]
    public const string VietGapPermittedStatusInvalidValue = "InputProduct.VietGapPermittedStatus.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Pre-harvest interval days cannot be negative.",
        Conditions = "Pre-harvest interval days is strictly less than zero.",
        Distinctions = "Enforces non-negative PHI withholding days per TCVN 11892-1:2017 §3.2.3.1.")]
    public const string PreHarvestIntervalDaysNegative = "InputProduct.PreHarvestIntervalDays.Negative";

    [ValidationCodeMetadata(
        Description = "Re-entry interval hours cannot be negative.",
        Conditions = "Re-entry interval hours is strictly less than zero.",
        Distinctions = "Enforces non-negative worker safety re-entry hours per TCVN 11892-1:2017 §3.2.2.4.")]
    public const string ReEntryIntervalHoursNegative = "InputProduct.ReEntryIntervalHours.Negative";

    [ValidationCodeMetadata(
        Description = "Usage restriction note exceeds the maximum length.",
        Conditions = "Trimmed usage restriction note exceeds 500 characters.",
        Distinctions = "Optional usage restriction note storage cap.")]
    public const string UsageRestrictionNoteTooLong = "InputProduct.UsageRestrictionNote.TooLong";
}
