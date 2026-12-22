using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class UnitErrors
{
    public const string CodeAlreadyExistsCode = "Unit.CodeAlreadyExists";
    public const string NameAlreadyExistsCode = "Unit.NameAlreadyExists";

    [ErrorMetadata(CodeAlreadyExistsCode,
        Description = "The unit code already exists.",
        Conditions = "The normalized code is already used by another unit, including inactive units.",
        Distinctions = "Distinct from a duplicate unit name.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error CodeAlreadyExists(string code, string existingName) =>
        Error.Conflict(CodeAlreadyExistsCode,
            $"Unit code '{code}' is already used by unit '{existingName}'. Please enter a different code.");

    [ErrorMetadata(NameAlreadyExistsCode,
        Description = "The unit name already exists.",
        Conditions = "The trimmed name is already used by another unit, excluding the record being updated.",
        Distinctions = "Comparison follows the current DB collation; no unique name constraint is added.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NameAlreadyExists(string name, string? existingCode) =>
        Error.Conflict(NameAlreadyExistsCode, existingCode is null
            ? $"Unit name '{name}' is already in use. Please enter a different name."
            : $"Unit name '{name}' is already used by unit with code '{existingCode}'. Please enter a different name.");

    public const string NotFoundCode = "Unit.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The unit was not found.",
        Conditions = "The requested unit ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Unit with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "The unit is already inactive.",
        Conditions = "Attempting to retire a unit that is already in Inactive status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyInactive =
        Error.Conflict("Unit.AlreadyInactive", "The unit is already retired or inactive.");

    [ErrorMetadata(
        Description = "The unit is already active.",
        Conditions = "Attempting to activate a unit that is already in Active status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("Unit.AlreadyActive", "The unit is already active.");
}
