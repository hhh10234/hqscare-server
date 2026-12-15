using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InputHandoverErrors
{
    public const string NotFoundCode = "InputHandover.NotFound";
    public const string HandoverExceedsAllocationCode = "InputHandover.HandoverExceedsAllocation";
    public const string HandoverExceedsAvailableStockCode = "InputHandover.HandoverExceedsAvailableStock";
    public const string InvalidHandoverStatusCode = "InputHandover.InvalidHandoverStatus";
    public const string ReceivedQuantityRequiredCode = "InputHandover.ReceivedQuantityRequired";
    public const string DiscrepancyReasonRequiredCode = "InputHandover.DiscrepancyReasonRequired";

    [ErrorMetadata(NotFoundCode,
        Description = "The input handover record was not found.",
        Conditions = "The specified input handover identifier does not exist or does not belong to the orchard.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Input handover with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Handover quantity exceeds remaining allocated quantity for the orchard.",
        Conditions = "Attempting to create a handover line where HandoverQuantity exceeds the remaining allocated quota.",
        Distinctions = "Enforces orchard allocation ceiling per SPEC FE-01:133.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HandoverExceedsAllocation =
        Error.Validation(HandoverExceedsAllocationCode, "Handover quantity exceeds the remaining allocated quantity for this orchard.");

    [ErrorMetadata(
        Description = "Handover quantity exceeds available cooperative stock.",
        Conditions = "Attempting to create a handover line where HandoverQuantity exceeds the total received from supplier minus already handed over.",
        Distinctions = "Enforces physical cooperative stock availability ceiling per SPEC FE-01:134.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HandoverExceedsAvailableStock =
        Error.Validation(HandoverExceedsAvailableStockCode, "Handover quantity exceeds the available stock received from the supplier.");

    [ErrorMetadata(
        Description = "Invalid handover status for this operation.",
        Conditions = "Attempting to confirm or modify a handover record that is not in WaitingForConfirmation status.",
        Distinctions = "Enforces handover lifecycle state preconditions per SPEC FE-01:135.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidHandoverStatus =
        Error.Validation(InvalidHandoverStatusCode, "Handover record must be in WaitingForConfirmation status.");

    [ErrorMetadata(
        Description = "Received quantity is required and must be non-negative.",
        Conditions = "Confirming handover with missing or negative received quantity.",
        Distinctions = "Enforces non-negative received quantity upon handover confirmation per SPEC FE-01:136.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceivedQuantityRequired =
        Error.Validation(ReceivedQuantityRequiredCode, "Received quantity is required and must be non-negative.");

    [ErrorMetadata(
        Description = "Discrepancy reason is required when received quantity differs from handover quantity.",
        Conditions = "ReceivedQuantity != HandoverQuantity and DiscrepancyReason is empty or null.",
        Distinctions = "Enforces audit explanation for quantity discrepancy per SPEC FE-01:137.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DiscrepancyReasonRequired =
        Error.Validation(DiscrepancyReasonRequiredCode, "A discrepancy reason is required when received quantity differs from handover quantity.");
}
