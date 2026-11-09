namespace HQSCare.Application.Common.Validation;

public static class InputProductValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Input product identifier is required.",
        Conditions = "The target identifier is an empty GUID.",
        Distinctions = "Identifies a catalog product, not the actor.")]
    public const string IdRequired = "InputProduct.Id.Required";

    [ValidationCodeMetadata(
        Description = "Status is invalid.",
        Conditions = "The optional status filter is outside Active and Inactive.",
        Distinctions = "An omitted filter includes both statuses.")]
    public const string StatusInvalidValue = "InputProduct.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Category exceeds the maximum length.",
        Conditions = "The category filter exceeds 50 characters.",
        Distinctions = "Matches the catalog category storage limit.")]
    public const string CategoryTooLong = "InputProduct.Category.TooLong";
}
