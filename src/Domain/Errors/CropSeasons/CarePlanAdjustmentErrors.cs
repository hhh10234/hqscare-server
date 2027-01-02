using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CarePlanAdjustmentErrors
{
    public const string NotFoundCode = "CarePlanAdjustment.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The requested protocol deviation was not found.",
        Conditions = "The adjustment is missing, is not a reportable deviation, or lacks a valid season and orchard context.",
        Distinctions = "Read-only cooperative deviation detail; does not imply exception review eligibility.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid adjustmentId) =>
        Error.NotFound(NotFoundCode, $"Protocol deviation '{adjustmentId}' was not found.");
}
