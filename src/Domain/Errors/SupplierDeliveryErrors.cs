using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SupplierDeliveryErrors
{
    public const string NotFoundCode = "SupplierDelivery.NotFound";
    public const string ExcessDeliveryNoteRequiredCode = "SupplierDelivery.ExcessDeliveryNoteRequired";
    public const string ReceivedQuantityMustBePositiveCode = "SupplierDelivery.ReceivedQuantityMustBePositive";
    public const string InvalidPriorReceivedQuantityCode = "SupplierDelivery.InvalidPriorReceivedQuantity";
    public const string ExcessReceiptConfirmationRequiredCode = "SupplierDelivery.ExcessReceiptConfirmationRequired";

    [ErrorMetadata(NotFoundCode,
        Description = "The supplier delivery record was not found.",
        Conditions = "The specified supplier delivery identifier does not exist.",
        Distinctions = "Distinct from campaign or handover errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Supplier delivery with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Note is required when total received quantity exceeds purchased quantity.",
        Conditions = "Receipt from supplier exceeds the purchased quantity and no explanatory note is provided.",
        Distinctions = "Enforces excess receipt justification per SPEC FE-01:132.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExcessDeliveryNoteRequired =
        Error.Validation(ExcessDeliveryNoteRequiredCode, "An explanatory note is required when total received quantity exceeds purchased quantity.");

    [ErrorMetadata(
        Description = "Received quantity must be greater than zero.",
        Conditions = "Adding a delivery line or creating a delivery line with received quantity less than or equal to zero.",
        Distinctions = "Enforces strictly positive received quantity per SPEC FE-01:147.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceivedQuantityMustBePositive =
        Error.Validation(ReceivedQuantityMustBePositiveCode, "Received quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Prior received quantity from other deliveries cannot be negative.",
        Conditions = "Adding a delivery line when prior received quantity from other deliveries is less than zero.",
        Distinctions = "Enforces non-negative prior delivery quantity per SPEC FE-01:148.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidPriorReceivedQuantity =
        Error.Validation(InvalidPriorReceivedQuantityCode, "Prior received quantity from other deliveries cannot be negative.");

    [ErrorMetadata(
        Description = "Explicit confirmation is required when cumulative delivery receipts exceed purchased quantity.",
        Conditions = "Cumulative delivery receipts exceed purchased quantity and explanatory note is provided, but explicit confirmation is not given.",
        Distinctions = "Enforces explicit cooperative representative confirmation for excess delivery receipt per SPEC FE-01:150.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExcessReceiptConfirmationRequired =
        Error.Validation(ExcessReceiptConfirmationRequiredCode, "Explicit confirmation is required when cumulative delivery receipts exceed purchased quantity.");
}
