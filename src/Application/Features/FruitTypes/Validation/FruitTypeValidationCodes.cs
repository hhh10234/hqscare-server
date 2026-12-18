using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.FruitTypes.Validation;

public static class FruitTypeValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Active status is required.",
        Conditions = "The isActive field is missing or null.",
        Distinctions = "False requests retirement and true requests activation.")]
    public const string IsActiveRequired = "FruitType.IsActive.Required";

    [ValidationCodeMetadata(
        Description = "Code is required.",
        Conditions = "Code is missing, empty, or whitespace.",
        Distinctions = "The code is entered manually by the representative.")]
    public const string CodeRequired = "FruitType.Code.Required";

    [ValidationCodeMetadata(
        Description = "Code exceeds the maximum length.",
        Conditions = "Trimmed code exceeds 50 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string CodeTooLong = "FruitType.Code.TooLong";

    [ValidationCodeMetadata(
        Description = "Name is required.",
        Conditions = "Name is missing, empty, or whitespace.",
        Distinctions = "Name uniqueness is checked by the command handler.")]
    public const string NameRequired = "FruitType.Name.Required";

    [ValidationCodeMetadata(
        Description = "Name exceeds the maximum length.",
        Conditions = "Trimmed name exceeds 150 characters.",
        Distinctions = "Uses the existing database storage limit.")]
    public const string NameTooLong = "FruitType.Name.TooLong";

    [ValidationCodeMetadata(
        Description = "Name contains a disallowed Unicode character.",
        Conditions = "The bound name contains U+FFFE.",
        Distinctions = "Malformed JSON is handled by model binding instead.")]
    public const string NameInvalidUnicode = "FruitType.Name.InvalidUnicode";

    [ValidationCodeMetadata(
        Description = "Description exceeds the maximum length.",
        Conditions = "Trimmed description exceeds 500 characters.",
        Distinctions = "Description is optional; whitespace becomes null.")]
    public const string DescriptionTooLong = "FruitType.Description.TooLong";

    [ValidationCodeMetadata(
        Description = "Fruit type identifier is required.",
        Conditions = "The route identifier is an empty GUID.",
        Distinctions = "This is the target record identifier, not the actor.")]
    public const string IdRequired = "FruitType.Id.Required";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "The original version is missing, null, or empty.",
        Distinctions = "Stale versions return a concurrency conflict instead.")]
    public const string RowVersionRequired = "FruitType.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid length.",
        Conditions = "A non-empty decoded version does not contain exactly eight bytes.",
        Distinctions = "Malformed base64 is handled by model binding.")]
    public const string RowVersionInvalidFormat = "FruitType.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Status is invalid.",
        Conditions = "The optional status filter is outside Active and Inactive.",
        Distinctions = "Null means no status filter.")]
    public const string StatusInvalidValue = "FruitType.Status.InvalidValue";
}
