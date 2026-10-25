using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InputProductErrors
{
    public const string NotFoundCode = "InputProduct.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The input product was not found.",
        Conditions = "The requested input product ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Input product with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "The input product is already inactive.",
        Conditions = "Attempting to retire an input product that is already in Inactive status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyInactive =
        Error.Conflict("InputProduct.AlreadyInactive", "The input product is already retired or inactive.");

    [ErrorMetadata(
        Description = "The input product is already active.",
        Conditions = "Attempting to activate an input product that is already in Active status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("InputProduct.AlreadyActive", "The input product is already active.");
}
