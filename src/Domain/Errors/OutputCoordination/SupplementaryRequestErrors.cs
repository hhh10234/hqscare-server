using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SupplementaryRequestErrors
{
    [ErrorMetadata(
        Description = "The supplementary request has linked delivery lots.",
        Conditions = "Attempting to correct a request after a lot has been recorded against it.",
        Distinctions = "Closing remains available and preserves all linked lots.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EditHasDeliveries =
        Error.Conflict("SupplementaryRequest.EditHasDeliveries", "A supplementary request with linked delivery lots cannot be corrected.");

    public const string QuantityExceedsRemainingCode = "SupplementaryRequest.QuantityExceedsRemaining";
    [ErrorMetadata(Description = "Supplementary quantity exceeds the available remaining quantity.", Conditions = "Batch quantity exceeds required minus accepted and per-request reservations.", Distinctions = "Pending QC remains reserved even after deadline; contract required quantity does not increase.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityExceedsRemaining = Error.Validation(QuantityExceedsRemainingCode, "Supplementary quantity exceeds the available remaining quantity.");
    public const string ResponseInformationRequiredCode = "SupplementaryRequest.ResponseInformationRequired";
    public const string ResponseInformationTooLongCode = "SupplementaryRequest.ResponseInformationTooLong";

    [ErrorMetadata(
        Description = "Response information is required.",
        Conditions = "Response information is null, empty, or whitespace.",
        Distinctions = "New supplementary requests require explicit response information; the legacy migration marker is not a default.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseInformationRequired =
        Error.Validation(ResponseInformationRequiredCode, "Response information is required.");

    [ErrorMetadata(
        Description = "Response information must not exceed 500 characters.",
        Conditions = "Response information exceeds the nvarchar(500) storage limit.",
        Distinctions = "Input is rejected before trimming or persistence rather than silently truncated.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseInformationTooLong =
        Error.Validation(ResponseInformationTooLongCode, "Response information must not exceed 500 characters.");

    public const string AlreadyClosedCode = "SupplementaryRequest.AlreadyClosed";

    [ErrorMetadata(
        Description = "The supplementary request is already closed.",
        Conditions = "Closing a supplementary request that is not open.",
        Distinctions = "Contract closure skips closed requests, so this is not returned by the HTTP API.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyClosed =
        Error.Conflict(AlreadyClosedCode, "The supplementary request is already closed.");

    public const string NotFoundCode = "SupplementaryRequest.NotFound";
    public const string ShortageConditionNotMetCode = "SupplementaryRequest.ShortageConditionNotMet";
    public const string AdditionalQuantityMustBePositiveCode = "SupplementaryRequest.AdditionalQuantityMustBePositive";

    [ErrorMetadata(NotFoundCode,
        Description = "The supplementary request was not found.",
        Conditions = "The specified supplementary request identifier does not exist or does not belong to the orchard.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Supplementary request with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Supplementary request cannot be created when shortage condition is not met.",
        Conditions = "Attempting to create a supplementary request when total QC accepted quantity already meets or exceeds required quantity.",
        Distinctions = "Enforces shortage guard per SPEC FE-02:158.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ShortageConditionNotMet =
        Error.Validation(ShortageConditionNotMetCode, "Supplementary requests can only be issued when accepted quantity is strictly less than required quantity.");

    [ErrorMetadata(
        Description = "Additional requested quantity must be greater than zero.",
        Conditions = "Additional quantity is less than or equal to zero.",
        Distinctions = "Enforces strictly positive additional quantity for supplementary requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdditionalQuantityMustBePositive =
        Error.Validation(AdditionalQuantityMustBePositiveCode, "Additional requested quantity must be greater than zero.");
}
