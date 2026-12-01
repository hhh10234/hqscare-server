using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CareActionErrors
{
    public const string NotFoundCode = "CareAction.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The care action was not found.",
        Conditions = "The requested care action ID does not exist in the database or does not belong to the orchard.",
        Distinctions = "Distinct from validation errors; enforces tenant ownership isolation.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Care action with identifier '{id}' was not found.");
}
