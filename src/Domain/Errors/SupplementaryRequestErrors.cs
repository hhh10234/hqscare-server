using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SupplementaryRequestErrors
{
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
