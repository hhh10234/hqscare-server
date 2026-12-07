using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OutputContractErrors
{
    public const string CodeAlreadyExistsCode = "OutputContract.CodeAlreadyExists";

    [ErrorMetadata(Description = "The output contract code already exists.",
        Conditions = "SQL unique contract-code constraint rejects a duplicate code.",
        Distinctions = "Only the identified output contract code unique index maps to this conflict.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CodeAlreadyExists =
        Error.Conflict(CodeAlreadyExistsCode, "The output contract code already exists.");
    public const string NotFoundCode = "OutputContract.NotFound";
    public const string ExpiryDatePrecedesSigningCode = "OutputContract.ExpiryDatePrecedesSigning";
    public const string ContractAlreadyCompletedCode = "OutputContract.ContractAlreadyCompleted";
    public const string ContractCompletionConditionsNotMetCode = "OutputContract.ContractCompletionConditionsNotMet";
    public const string FinalHandoverDocumentRequiredCode = "OutputContract.FinalHandoverDocumentRequired";
    public const string BuyerDeliveryExceedsAcceptedQuantityCode = "OutputContract.BuyerDeliveryExceedsAcceptedQuantity";
    public const string ContractNotOpenCode = "OutputContract.ContractNotOpen";
    public const string DeliveryLotAwaitingInspectionCode = "OutputContract.DeliveryLotAwaitingInspection";
    public const string ContractHasDeliveryLotsCode = "OutputContract.ContractHasDeliveryLots";
    public const string BuyerDeliveriesMismatchCode = "OutputContract.BuyerDeliveriesMismatch";

    [ErrorMetadata(
        Description = "The output contract has been closed short or cancelled.",
        Conditions = "Any FE-02 mutation targets a contract in Closed Short or Cancelled status.",
        Distinctions = "Completed contracts keep OutputContract.ContractAlreadyCompleted; this code covers the other ended states.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContractNotOpen =
        Error.Conflict(ContractNotOpenCode, "The output contract has been closed short or cancelled and is immutable.");

    [ErrorMetadata(
        Description = "A delivery lot of the contract is still awaiting inspection.",
        Conditions = "Closing the contract short while at least one delivery lot is in Delivered status.",
        Distinctions = "Close short only; completion keeps OutputContract.ContractCompletionConditionsNotMet.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveryLotAwaitingInspection =
        Error.Validation(DeliveryLotAwaitingInspectionCode, "A delivery lot of the contract is still awaiting inspection.");

    [ErrorMetadata(
        Description = "The contract already has delivery lots and cannot be cancelled.",
        Conditions = "Cancelling a contract for which at least one delivery lot has been recorded.",
        Distinctions = "Such a contract can only be closed short.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContractHasDeliveryLots =
        Error.Conflict(ContractHasDeliveryLotsCode, "The contract already has delivery lots and cannot be cancelled.");

    [ErrorMetadata(
        Description = "Buyer delivery lines must cover every contract item exactly once.",
        Conditions = "Closing short with a missing contract item or a line for an item of another contract.",
        Distinctions = "Quantity limits are reported by OutputContract.BuyerDeliveryExceedsAcceptedQuantity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BuyerDeliveriesMismatch =
        Error.Validation(BuyerDeliveriesMismatchCode, "Buyer delivery lines must cover every contract item exactly once.");

    [ErrorMetadata(NotFoundCode,
        Description = "The output contract was not found.",
        Conditions = "The specified output contract identifier does not exist.",
        Distinctions = "Distinct from contract item or delivery lot errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Output contract with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Contract expiry date cannot precede the signing date.",
        Conditions = "ExpiryDate is strictly earlier than SigningDate.",
        Distinctions = "Enforces chronological consistency on contract dates per SPEC FE-02:154.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExpiryDatePrecedesSigning =
        Error.Validation(ExpiryDatePrecedesSigningCode, "Contract expiry date cannot be earlier than the signing date.");

    [ErrorMetadata(
        Description = "The output contract has already been completed.",
        Conditions = "Attempting to create delivery lots, modify items, or issue requests on a completed contract.",
        Distinctions = "Enforces contract terminal immutability and the approved FE-02 API conflict contract.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContractAlreadyCompleted =
        Error.Conflict(ContractAlreadyCompletedCode, "The output contract has already been completed and is immutable.");

    [ErrorMetadata(
        Description = "A final handover document is required.",
        Conditions = "Completion is attempted with a null, empty, or whitespace final document reference.",
        Distinctions = "Distinct from insufficient accepted quantity and pending quality inspection.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error FinalHandoverDocumentRequired =
        Error.Validation(FinalHandoverDocumentRequiredCode, "A final handover document is required.");

    [ErrorMetadata(
        Description = "Buyer delivery quantity cannot exceed the accepted quantity.",
        Conditions = "A buyer delivery quantity is greater than the QC accepted total of its contract item.",
        Distinctions = "Checks each item independently without offsetting a shortage against another item.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BuyerDeliveryExceedsAcceptedQuantity =
        Error.Validation(BuyerDeliveryExceedsAcceptedQuantityCode, "Buyer delivery quantity cannot exceed the accepted quantity.");

    [ErrorMetadata(
        Description = "Contract completion conditions have not been met.",
        Conditions = "Attempting to complete contract when accepted quantity is insufficient, lots remain pending QC, or final handover details are missing.",
        Distinctions = "Enforces completion prerequisite invariants per SPEC FE-02:167.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContractCompletionConditionsNotMet =
        Error.Validation(ContractCompletionConditionsNotMetCode, "Contract completion conditions not met: ensure sufficient QC accepted volume, zero pending lots, and final handover details.");

    public const string NoChangesCode = "OutputContract.NoChanges";

    [ErrorMetadata(
        Description = "The amendment does not change the contract.",
        Conditions = "Header, items and removed items equal the current contract and no appendix is attached.",
        Distinctions = "Nothing is saved; no amendment, history or notification is recorded.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoChanges = Error.Validation(NoChangesCode, "The amendment does not change the contract.");
}
