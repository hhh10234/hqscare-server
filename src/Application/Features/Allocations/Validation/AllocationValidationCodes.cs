using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Allocations.Validation;

public static class AllocationValidationCodes
{
    [ValidationCodeMetadata(Description = "Allocation concurrency and confirmation inputs are invalid.", Conditions = "Snapshot/token or required confirmation values are missing, or reason exceeds 500 characters.",
        Distinctions = "Snapshot authentication and state comparison occur under the contract lock.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ApplyInvalidValue = "ContractAllocation.Apply.InvalidValue";
    [ValidationCodeMetadata(Description = "Allocation pairs are required.", Conditions = "Pairs are null or empty.", Distinctions = "Preview is an explicit patch.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PairsRequired = "ContractAllocation.Pairs.Required";
    [ValidationCodeMetadata(Description = "Allocation pair is invalid.", Conditions = "Duplicate pair, empty target, or a quantity out of range or with more than three decimals.", Distinctions = "Zero allocation is permitted.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PairsInvalidValue = "ContractAllocation.Pairs.InvalidValue";

    [ValidationCodeMetadata(Description = "Allocation or supplementary request response is invalid.", Conditions = "Missing identifier, action other than Accept or Decline, reason over 500 characters, or row version not 8 bytes.",
        Distinctions = "A decline without reason uses ContractAllocation.DeclineReasonRequired.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ResponseInvalidValue = "ContractAllocation.Response.InvalidValue";
    [ValidationCodeMetadata(Description = "Commitment adjustment input is invalid.", Conditions = "Missing identifier or quantity, decision other than Approve or Reject, reason or note over 500 characters, or row version not 8 bytes.",
        Distinctions = "Business rules on quantity use CommitmentAdjustment.InvalidQuantity and BelowDelivered.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdjustmentInvalidValue = "CommitmentAdjustment.Input.InvalidValue";
}
