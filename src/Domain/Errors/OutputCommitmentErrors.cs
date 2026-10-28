using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OutputCommitmentErrors
{
    public const string NotFoundCode = "OutputCommitment.NotFound";
    public const string ResponseDeadlineExpiredCode = "OutputCommitment.ResponseDeadlineExpired";
    public const string QuantityMustBePositiveCode = "OutputCommitment.QuantityMustBePositive";

    [ErrorMetadata(NotFoundCode,
        Description = "The output commitment was not found.",
        Conditions = "The specified output commitment identifier does not exist or does not belong to the orchard.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Output commitment with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Response deadline for this supply request item has expired.",
        Conditions = "Submitting, revising, or withdrawing a commitment after ResponseDeadline.",
        Distinctions = "Enforces response window guard per SPEC FE-02:157.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseDeadlineExpired =
        Error.Validation(ResponseDeadlineExpiredCode, "The response deadline for this supply request item has expired.");

    [ErrorMetadata(
        Description = "Committed quantity must be greater than zero.",
        Conditions = "Committed quantity is less than or equal to zero.",
        Distinctions = "Enforces strictly positive committed volume.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityMustBePositive =
        Error.Validation(QuantityMustBePositiveCode, "Committed quantity must be greater than zero.");
}
