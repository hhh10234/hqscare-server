using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Varieties.Validation;

public static class VarietyValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Fruit type identifier is required.",
        Conditions = "Creating a variety with an empty parent ID, or filtering with an empty parent ID.",
        Distinctions = "The parent ID may be shared by multiple varieties; existence is checked separately.")]
    public const string FruitTypeIdRequired = "Variety.FruitTypeId.Required";

    [ValidationCodeMetadata(
        Description = "Active status is required.",
        Conditions = "The isActive field is missing or null.",
        Distinctions = "False requests retirement and true requests activation.")]
    public const string IsActiveRequired = "Variety.IsActive.Required";

    [ValidationCodeMetadata(
        Description = "Code is required.",
        Conditions = "Code is missing, empty, or whitespace.",
        Distinctions = "The code is entered manually by the representative.")]
    public const string CodeRequired = "Variety.Code.Required";

    [ValidationCodeMetadata(
        Description = "Code exceeds the maximum length.",
        Conditions = "Trimmed code exceeds 50 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string CodeTooLong = "Variety.Code.TooLong";

    [ValidationCodeMetadata(
        Description = "Name is required.",
        Conditions = "Name is missing, empty, or whitespace.",
        Distinctions = "Name uniqueness is checked by the command handler.")]
    public const string NameRequired = "Variety.Name.Required";

    [ValidationCodeMetadata(
        Description = "Name exceeds the maximum length.",
        Conditions = "Trimmed name exceeds 150 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string NameTooLong = "Variety.Name.TooLong";

    [ValidationCodeMetadata(
        Description = "Name contains a disallowed Unicode character.",
        Conditions = "The bound name contains U+FFFE.",
        Distinctions = "Malformed JSON is handled by model binding instead.")]
    public const string NameInvalidUnicode = "Variety.Name.InvalidUnicode";

    [ValidationCodeMetadata(
        Description = "Description exceeds the maximum length.",
        Conditions = "Trimmed description exceeds 500 characters.",
        Distinctions = "Description is optional; whitespace becomes null.")]
    public const string DescriptionTooLong = "Variety.Description.TooLong";

    [ValidationCodeMetadata(
        Description = "Variety identifier is required.",
        Conditions = "The route identifier is an empty GUID.",
        Distinctions = "This is the target record identifier, not the actor.")]
    public const string IdRequired = "Variety.Id.Required";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "The original version is missing, null, or empty.",
        Distinctions = "Stale versions return a concurrency conflict instead.")]
    public const string RowVersionRequired = "Variety.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid length.",
        Conditions = "A non-empty decoded version does not contain exactly eight bytes.",
        Distinctions = "Malformed base64 is handled by model binding.")]
    public const string RowVersionInvalidFormat = "Variety.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Status is invalid.",
        Conditions = "The optional status filter is outside Active and Inactive.",
        Distinctions = "Null means no status filter.")]
    public const string StatusInvalidValue = "Variety.Status.InvalidValue";
}
