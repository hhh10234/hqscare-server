using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CropCatalog.Validation;

public static class CropCatalogValidationCodes
{
    [ValidationCodeMetadata(
        Description = "A non-empty fruit type identifier is required.",
        Conditions = "The varieties request omits fruitTypeId or either request supplies an empty GUID.",
        Distinctions = "The fruit types request may omit the filter. A non-empty identifier for an unknown type yields no items.")]
    public const string FruitTypeIdRequired = "CropCatalog.FruitTypeId.Required";

    [ValidationCodeMetadata(
        Description = "The catalog status filter is invalid.",
        Conditions = "A supplied status is outside the Active and Inactive values.",
        Distinctions = "Omit the filter to include both statuses. Unparseable query values use the common model binding error.")]
    public const string StatusInvalidValue = "CropCatalog.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "The catalog filter scope is invalid.",
        Conditions = "A supplied filterScope is outside the FruitType and Variety values.",
        Distinctions = "Omit the scope to match both catalog levels. Unparseable query values use the common model binding error.")]
    public const string FilterScopeInvalidValue = "CropCatalog.FilterScope.InvalidValue";

    [ValidationCodeMetadata(
        Description = "The variety continuation cursor is invalid.",
        Conditions = "The cursor is empty, too long, malformed, expired, or belongs to a different fruit type or filter.",
        Distinctions = "Restart from the first batch without a cursor. Changing page size alone preserves a valid cursor.")]
    public const string CursorInvalidValue = "CropCatalog.Cursor.InvalidValue";
}
