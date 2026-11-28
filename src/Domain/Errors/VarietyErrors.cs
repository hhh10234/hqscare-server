using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class VarietyErrors
{
    public const string CodeAlreadyExistsCode = "Variety.CodeAlreadyExists";
    public const string NameAlreadyExistsCode = "Variety.NameAlreadyExists";

    [ErrorMetadata(CodeAlreadyExistsCode,
        Description = "The variety code already exists within the selected fruit type.",
        Conditions = "The normalized code is already used by a variety with the same FruitTypeId, including inactive entries.",
        Distinctions = "The same code under a different fruit type is allowed by the existing database constraint.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error CodeAlreadyExists(string code, string existingName) =>
        Error.Conflict(CodeAlreadyExistsCode,
            $"Variety code '{code}' is already used by variety '{existingName}' in this fruit type. Please enter a different code.");

    [ErrorMetadata(NameAlreadyExistsCode,
        Description = "The variety name already exists within the selected fruit type.",
        Conditions = "The trimmed name is used by another variety with the same FruitTypeId, including inactive entries.",
        Distinctions = "Names under different fruit types are allowed; comparison follows the current database collation.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NameAlreadyExists(string name, string? existingCode) =>
        Error.Conflict(NameAlreadyExistsCode, existingCode is null
            ? $"Variety name '{name}' is already used in this fruit type. Please enter a different name."
            : $"Variety name '{name}' is already used by variety with code '{existingCode}' in this fruit type. Please enter a different name.");

    public const string NotFoundCode = "Variety.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The variety was not found.",
        Conditions = "The requested variety ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Variety with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "The variety is already inactive.",
        Conditions = "Attempting to retire a variety that is already in Inactive status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyInactive =
        Error.Conflict("Variety.AlreadyInactive", "The variety is already retired or inactive.");

    [ErrorMetadata(
        Description = "The variety is already active.",
        Conditions = "Attempting to activate a variety that is already in Active status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("Variety.AlreadyActive", "The variety is already active.");

    [ErrorMetadata(
        Description = "The variety is retired.",
        Conditions = "A new plant references a variety whose Status is Inactive.",
        Distinctions = "Distinct from Variety.AlreadyInactive (retiring an already retired variety).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error Inactive =
        Error.Conflict("Variety.Inactive", "The variety is retired and cannot be used for new plants.");
}
