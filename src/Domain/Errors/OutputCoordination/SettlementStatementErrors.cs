using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

// AMENDMENT-v0.9 §5: member settlement statements (UC-097 to UC-099).
public static class SettlementStatementErrors
{
    public const string NotFoundCode = "SettlementStatement.NotFound";
    [ErrorMetadata(NotFoundCode, Description = "The settlement statement was not found.",
        Conditions = "The identifier does not exist, or the statement belongs to an orchard the caller does not own.",
        Distinctions = "A draft does not exist for the orchard owner.", DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) => Error.NotFound(NotFoundCode, $"Settlement statement with identifier '{id}' was not found.");

    public const string ContractNotEndedCode = "SettlementStatement.ContractNotEnded";
    [ErrorMetadata(ContractNotEndedCode, Description = "The contract has not been completed or closed short.",
        Conditions = "Preparing or issuing statements for an open or cancelled contract.",
        Distinctions = "End the contract first (UC-031).", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContractNotEnded = Error.Conflict(ContractNotEndedCode, "Statements can only be prepared for a completed or closed short contract.");

    public const string LotsPendingCode = "SettlementStatement.LotsPending";
    [ErrorMetadata(LotsPendingCode, Description = "A lot still awaits receipt or inspection (MSG-126).",
        Conditions = "Preparing statements while a delivery lot of the contract is not inspected.",
        Distinctions = "Cancelled lots do not count.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LotsPending = Error.Conflict(LotsPendingCode, "A delivery lot of the contract still awaits receipt or inspection.");

    public const string ShipmentsMissingCode = "SettlementStatement.ShipmentsMissing";
    [ErrorMetadata(ShipmentsMissingCode, Description = "The contract ended before shipments were recorded.",
        Conditions = "The contract has a buyer quantity but no shipment, so the quantity sold per orchard is unknown.",
        Distinctions = "Affects only contracts ended before shipment recording existed.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ShipmentsMissing = Error.Conflict(ShipmentsMissingCode, "The contract ended before shipments were recorded, so it cannot be settled.");

    public const string PriceMissingCode = "SettlementStatement.PriceMissing";
    [ErrorMetadata(PriceMissingCode, Description = "A supply request item has no member purchase price.",
        Conditions = "An orchard sold produce for an item that was published without a price.",
        Distinctions = "Affects only supply requests created before member prices were required.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PriceMissing = Error.Conflict(PriceMissingCode, "A supply request item of the contract has no member purchase price.");

    public const string NothingToSettleCode = "SettlementStatement.NothingToSettle";
    [ErrorMetadata(NothingToSettleCode, Description = "No orchard has anything to settle.",
        Conditions = "Every participating orchard already has an active statement, or no lot has a quantity to pay for.",
        Distinctions = "Cancel an issued statement to prepare it again.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NothingToSettle = Error.Validation(NothingToSettleCode, "There is nothing to settle for this contract.");

    public const string InvalidStatusCode = "SettlementStatement.InvalidStatus";
    [ErrorMetadata(InvalidStatusCode, Description = "The statement status does not allow this action.",
        Conditions = "Editing or issuing a statement that is not a draft, answering one that is not issued, or cancelling a draft, paid or cancelled one.",
        Distinctions = "Payment of an unconfirmed statement is SettlementStatement.NotConfirmed.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStatus = Error.Conflict(InvalidStatusCode, "The settlement statement status does not allow this action.");

    public const string DraftOutdatedCode = "SettlementStatement.DraftOutdated";
    [ErrorMetadata(DraftOutdatedCode, Description = "The source figures changed after the draft was calculated.",
        Conditions = "A return, input handover or another statement changed a line of the draft before it was issued.",
        Distinctions = "Prepare the statements again, review them and issue.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DraftOutdated = Error.Conflict(DraftOutdatedCode, "The draft no longer matches the current figures; prepare it again.");

    public const string DeductionInvalidCode = "SettlementStatement.DeductionInvalid";
    [ErrorMetadata(DeductionInvalidCode, Description = "A deduction is invalid.",
        Conditions = "An excluded input line is not on the draft, or another deduction has no description, a description above 200 characters or an amount that is not a positive whole number.",
        Distinctions = "Input advances and service fees are calculated by the system.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeductionInvalid = Error.Validation(DeductionInvalidCode, "A deduction is invalid.");

    public const string InputAlreadyDeductedCode = "SettlementStatement.InputAlreadyDeducted";
    [ErrorMetadata(InputAlreadyDeductedCode, Description = "An input handover line is already deducted in another statement.",
        Conditions = "Two active statements would deduct the same input handover line.",
        Distinctions = "Prepare the draft again to drop the line.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InputAlreadyDeducted = Error.Conflict(InputAlreadyDeductedCode, "An input handover line is already deducted in another statement.");

    public const string ReasonRequiredCode = "SettlementStatement.ReasonRequired";
    [ErrorMetadata(ReasonRequiredCode, Description = "A reason of at most 500 characters is required.",
        Conditions = "Cancelling or disputing a statement without a reason or with one above 500 characters.",
        Distinctions = "Confirming needs no reason.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReasonRequired = Error.Validation(ReasonRequiredCode, "A reason of at most 500 characters is required.");

    public const string NotConfirmedCode = "SettlementStatement.NotConfirmed";
    [ErrorMetadata(NotConfirmedCode, Description = "Only a confirmed statement can be paid (MSG-131).",
        Conditions = "Recording a payment for a statement that is not confirmed by the orchard.",
        Distinctions = "A paid statement cannot be paid again.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotConfirmed = Error.Conflict(NotConfirmedCode, "A payment can only be recorded for a confirmed statement.");

    public const string PaymentInvalidCode = "SettlementStatement.PaymentInvalid";
    [ErrorMetadata(PaymentInvalidCode, Description = "The payment information is invalid.",
        Conditions = "The date is missing, after today or before the issue date, or the reference is empty or above 100 characters.",
        Distinctions = "The amount always equals the payable amount.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PaymentInvalid = Error.Validation(PaymentInvalidCode, "The payment information is invalid.");

    public const string ReturnNotSettledCode = "SettlementStatement.ReturnNotSettled";
    [ErrorMetadata(ReturnNotSettledCode, Description = "Goods were returned after the statement was issued.",
        Conditions = "Recording a payment while a buyer return of this orchard is not part of the statement.",
        Distinctions = "Cancel the statement and issue it again; after payment an adjustment statement is used instead.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReturnNotSettled = Error.Conflict(ReturnNotSettledCode, "The buyer returned goods after this statement was issued; cancel it and issue it again.");
}
