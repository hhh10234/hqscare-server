using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class FruitTypeErrors
{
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
