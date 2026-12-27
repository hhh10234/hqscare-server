using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

// AMENDMENT-v0.8 B4 (GBR-142, UC-094, F6): decrease-only adjustment of a commitment with an accepted allocation.
public static class CommitmentAdjustmentErrors
{
    public const string NotFoundCode = "CommitmentAdjustment.NotFound";
    [ErrorMetadata(NotFoundCode, Description = "The commitment adjustment request was not found.", Conditions = "The identifier does not exist.",
        Distinctions = "Fail-closed 404.", DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) => Error.NotFound(NotFoundCode, $"Commitment adjustment request '{id}' was not found.");

    public const string NoAcceptedAllocationCode = "CommitmentAdjustment.NoAcceptedAllocation";
    [ErrorMetadata(NoAcceptedAllocationCode, Description = "The orchard has no accepted allocation for this commitment.",
        Conditions = "Requesting an adjustment while the accepted allocation quantity is zero.", Distinctions = "Revise or withdraw the commitment directly instead.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoAcceptedAllocation = Error.Conflict(NoAcceptedAllocationCode, "The orchard has no accepted allocation for this commitment.");

    public const string InvalidQuantityCode = "CommitmentAdjustment.InvalidQuantity";
    [ErrorMetadata(InvalidQuantityCode, Description = "The requested quantity must be lower than the committed quantity, not negative, with at most 4 decimal places.",
        Conditions = "Requested quantity < 0, >= committed quantity or more than 4 decimal places.", Distinctions = "Only decreases can be requested (F6).",
        DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidQuantity = Error.Validation(InvalidQuantityCode, "The requested quantity must be lower than the committed quantity.");

    public const string BelowDeliveredCode = "CommitmentAdjustment.BelowDelivered";
    [ErrorMetadata(BelowDeliveredCode, Description = "The requested quantity is below what the orchard has already delivered.",
        Conditions = "Requested quantity is lower than the counted delivered quantity of non-cancelled lots outside supplementary requests.",
        Distinctions = "Checked when requesting and again when approving.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BelowDelivered = Error.Validation(BelowDeliveredCode, "The requested quantity is below what the orchard has already delivered.");

    public const string PendingExistsCode = "CommitmentAdjustment.PendingExists";
    [ErrorMetadata(PendingExistsCode, Description = "The commitment already has a pending adjustment request.",
        Conditions = "Requesting a second adjustment while one is pending.", Distinctions = "Wait for the cooperative's decision.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PendingExists = Error.Conflict(PendingExistsCode, "The commitment already has a pending adjustment request.");

    public const string NotPendingCode = "CommitmentAdjustment.NotPending";
    [ErrorMetadata(NotPendingCode, Description = "The adjustment request has already been decided.", Conditions = "Deciding an approved or rejected request.",
        Distinctions = "Decisions are final.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotPending = Error.Conflict(NotPendingCode, "The adjustment request has already been decided.");

    public const string TextRequiredCode = "CommitmentAdjustment.TextRequired";
    [ErrorMetadata(TextRequiredCode, Description = "A reason (request) or note (rejection) of at most 500 characters is required.",
        Conditions = "Empty or longer than 500 characters.", Distinctions = "An approval note is optional.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TextRequired = Error.Validation(TextRequiredCode, "A reason or note of at most 500 characters is required.");
}
