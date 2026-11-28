using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class FruitTypeErrors
{
    public const string CodeAlreadyExistsCode = "FruitType.CodeAlreadyExists";
    public const string NameAlreadyExistsCode = "FruitType.NameAlreadyExists";

    [ErrorMetadata(CodeAlreadyExistsCode,
        Description = "The fruit type code already exists.",
        Conditions = "The normalized code is already used by another fruit type, including inactive entries.",
        Distinctions = "Distinct from a duplicate fruit type name.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error CodeAlreadyExists(string code, string existingName) =>
        Error.Conflict(CodeAlreadyExistsCode,
            $"Fruit type code '{code}' is already used by fruit type '{existingName}'. Please enter a different code.");

    [ErrorMetadata(NameAlreadyExistsCode,
        Description = "The fruit type name already exists.",
        Conditions = "The trimmed name is already used by another fruit type, including inactive entries.",
        Distinctions = "Name comparison follows the existing database collation; application check has no unique name constraint.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NameAlreadyExists(string name, string? existingCode) =>
        Error.Conflict(NameAlreadyExistsCode, existingCode is null
            ? $"Fruit type name '{name}' is already in use. Please enter a different name."
            : $"Fruit type name '{name}' is already used by fruit type with code '{existingCode}'. Please enter a different name.");
    public const string NotFoundCode = "FruitType.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The fruit type was not found.",
        Conditions = "The requested fruit type ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Fruit type with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "The fruit type is already inactive.",
        Conditions = "Attempting to retire a fruit type that is already in Inactive status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyInactive =
        Error.Conflict("FruitType.AlreadyInactive", "The fruit type is already retired or inactive.");

    [ErrorMetadata(
        Description = "The fruit type is already active.",
        Conditions = "Attempting to activate a fruit type that is already in Active status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("FruitType.AlreadyActive", "The fruit type is already active.");
}
