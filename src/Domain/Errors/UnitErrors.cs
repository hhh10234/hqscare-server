using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class UnitErrors
{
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
