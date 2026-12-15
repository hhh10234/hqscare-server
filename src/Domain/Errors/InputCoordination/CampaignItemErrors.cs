using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CampaignItemErrors
{
    public const string NotFoundCode = "CampaignItem.NotFound";
    public const string PurchasedQuantityAndPriceRequiredCode = "CampaignItem.PurchasedQuantityAndPriceRequired";
    public const string AllocationExceedsPurchasedQuantityCode = "CampaignItem.AllocationExceedsPurchasedQuantity";
    public const string ContextResolutionFailedCode = "CampaignItem.ContextResolutionFailed";

    [ErrorMetadata(NotFoundCode,
        Description = "The campaign item was not found.",
        Conditions = "The specified campaign item identifier does not exist.",
        Distinctions = "Distinct from campaign header not found errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Campaign item with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Purchased quantity and unit price are required upon purchase confirmation.",
        Conditions = "Confirming purchase with missing or negative purchased quantity or unit price.",
        Distinctions = "Enforces non-negative purchased quantity and unit price when confirming purchase per SPEC FE-01:129.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PurchasedQuantityAndPriceRequired =
        Error.Validation(PurchasedQuantityAndPriceRequiredCode, "Purchased quantity and unit price must be specified and non-negative upon purchase confirmation.");

    [ErrorMetadata(
        Description = "Total allocated quantity exceeds purchased quantity.",
        Conditions = "The sum of allocated quantities across all orchard demands exceeds the purchased quantity for the campaign item.",
        Distinctions = "Enforces allocation capacity upper bound per SPEC FE-01:131.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AllocationExceedsPurchasedQuantity =
        Error.Validation(AllocationExceedsPurchasedQuantityCode, "Total allocated quantity cannot exceed the purchased quantity.");

    [ErrorMetadata(
        Description = "Required contextual input demands could not be resolved or contain mismatched campaign item references.",
        Conditions = "Attempting to allocate input demand when contextual demands are unresolved or do not match the campaign item.",
        Distinctions = "Enforces fail-closed context resolution guard on input demand allocation per SPEC FE-01:145.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContextResolutionFailed =
        Error.Validation(ContextResolutionFailedCode, "Required contextual input demands could not be resolved or contain mismatched campaign item references.");
}
