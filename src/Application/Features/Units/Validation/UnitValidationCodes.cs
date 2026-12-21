using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Units.Validation;

public static class UnitValidationCodes
{
    [ValidationCodeMetadata(
        Description = "A link cannot be null.",
        Conditions = "An array contains a null item.",
        Distinctions = "An empty array is allowed.")]
    public const string InputProductLinksNullItem = "Unit.InputProductLinks.NullItem";

    [ValidationCodeMetadata(
        Description = "Each linked identifier must be unique.",
        Conditions = "Multiple items reference the same target.",
        Distinctions = "Role differences do not allow duplicate targets.")]
    public const string InputProductLinksDuplicate = "Unit.InputProductLinks.Duplicate";

    [ValidationCodeMetadata(
        Description = "A linked identifier is required.",
        Conditions = "The target identifier is missing or empty.",
        Distinctions = "The target must identify a catalog record.")]
    public const string InputProductIdRequired = "Unit.InputProductId.Required";

    [ValidationCodeMetadata(
        Description = "IsStockUnit is required.",
        Conditions = "The IsStockUnit flag is missing or null.",
        Distinctions = "False is a valid explicit value.")]
    public const string IsStockUnitRequired = "Unit.IsStockUnit.Required";

    [ValidationCodeMetadata(
        Description = "IsPurchaseUnit is required.",
        Conditions = "The IsPurchaseUnit flag is missing or null.",
        Distinctions = "False is a valid explicit value.")]
    public const string IsPurchaseUnitRequired = "Unit.IsPurchaseUnit.Required";

    [ValidationCodeMetadata(
        Description = "IsDefaultPurchase is required.",
        Conditions = "The IsDefaultPurchase flag is missing or null.",
        Distinctions = "False is a valid explicit value.")]
    public const string IsDefaultPurchaseRequired = "Unit.IsDefaultPurchase.Required";

    [ValidationCodeMetadata(
        Description = "Input product identifier must not be empty.",
        Conditions = "The filter contains an empty GUID.",
        Distinctions = "Omit the filter to include all units.")]
    public const string InputProductIdInvalid = "Unit.InputProductId.Invalid";

    [ValidationCodeMetadata(
        Description = "Active status is required.",
        Conditions = "The isActive field is missing or null.",
        Distinctions = "False requests retirement and true requests activation.")]
    public const string IsActiveRequired = "Unit.IsActive.Required";

    [ValidationCodeMetadata(
        Description = "Code is required.",
        Conditions = "Code is missing, empty, or whitespace.",
        Distinctions = "The code is entered manually by the representative.")]
    public const string CodeRequired = "Unit.Code.Required";

    [ValidationCodeMetadata(
        Description = "Code exceeds the maximum length.",
        Conditions = "Trimmed code exceeds 50 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string CodeTooLong = "Unit.Code.TooLong";

    [ValidationCodeMetadata(
        Description = "Name is required.",
        Conditions = "Name is missing, empty, or whitespace.",
        Distinctions = "Name uniqueness is checked by the command handler.")]
    public const string NameRequired = "Unit.Name.Required";

    [ValidationCodeMetadata(
        Description = "Name exceeds the maximum length.",
        Conditions = "Trimmed name exceeds 100 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string NameTooLong = "Unit.Name.TooLong";

    [ValidationCodeMetadata(
        Description = "Description exceeds the maximum length.",
        Conditions = "Trimmed description exceeds 500 characters.",
        Distinctions = "Description is optional; whitespace becomes null.")]
    public const string DescriptionTooLong = "Unit.Description.TooLong";

    [ValidationCodeMetadata(
        Description = "Unit identifier is required.",
        Conditions = "The route identifier is an empty GUID.",
        Distinctions = "This is the target record identifier, not the actor.")]
    public const string IdRequired = "Unit.Id.Required";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "The original version is missing, null, or empty.",
        Distinctions = "Stale versions return a concurrency conflict instead.")]
    public const string RowVersionRequired = "Unit.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid length.",
        Conditions = "A non-empty decoded version does not contain exactly eight bytes.",
        Distinctions = "Malformed base64 is handled by model binding.")]
    public const string RowVersionInvalidFormat = "Unit.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Status is invalid.",
        Conditions = "The optional status filter is outside Active and Inactive.",
        Distinctions = "Null means no status filter.")]
    public const string StatusInvalidValue = "Unit.Status.InvalidValue";
}
