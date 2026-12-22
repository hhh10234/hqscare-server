using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class ProductUnitErrors
{
    [ErrorMetadata(
        Description = "The product unit configuration is invalid.",
        Conditions = "A pair is invalid or duplicated, or the final set violates stock or default purchase rules.",
        Distinctions = "Applies to the complete product configuration after merging both sides.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidConfiguration =
        Error.Conflict("ProductUnit.InvalidConfiguration", "The product unit configuration is invalid.");

    [ErrorMetadata(
        Description = "Product unit links require active records.",
        Conditions = "A proposed link references an inactive unit or product.",
        Distinctions = "Missing records have separate not found errors.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error Inactive =
        Error.Conflict("ProductUnit.Inactive", "Product unit links require active records.");

    [ErrorMetadata(
        Description = "The product unit configuration is in use.",
        Conditions = "A link prevents deactivation or deletion, or the proposed change conflicts with inventory or an open campaign.",
        Distinctions = "Resolve dependencies before changing the configuration.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InUse =
        Error.Conflict("ProductUnit.InUse", "The product unit configuration is in use.");
}
