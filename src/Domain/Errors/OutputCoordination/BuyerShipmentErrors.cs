using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

// AMENDMENT-v0.9 §2, §3: shipments to the buyer and goods the buyer returns.
public static class BuyerShipmentErrors
{
    public const string NotFoundCode = "BuyerShipment.NotFound";
    [ErrorMetadata(NotFoundCode, Description = "The shipment was not found.",
        Conditions = "The specified shipment identifier does not exist.",
        Distinctions = "A line of another shipment is BuyerShipment.LinesInvalid.", DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) => Error.NotFound(NotFoundCode, $"Shipment with identifier '{id}' was not found.");

    public const string CodeAlreadyExistsCode = "BuyerShipment.CodeAlreadyExists";
    [ErrorMetadata(CodeAlreadyExistsCode, Description = "The shipment code is already used in this contract.",
        Conditions = "A second shipment of the same contract has the same code.",
        Distinctions = "The same code may be used in another contract.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CodeAlreadyExists = Error.Conflict(CodeAlreadyExistsCode, "The shipment code is already used in this contract.");

    public const string LinesInvalidCode = "BuyerShipment.LinesInvalid";
    [ErrorMetadata(LinesInvalidCode, Description = "The shipment or return lines are invalid.",
        Conditions = "No line, a repeated lot or shipment line, a lot that is not an inspected lot of the contract, or a quantity that is not positive with at most three decimals.",
        Distinctions = "Quantity limits are reported by BuyerShipment.ExceedsUnshipped and BuyerShipment.ReturnExceedsShipped.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LinesInvalid = Error.Validation(LinesInvalidCode, "The shipment or return lines are invalid.");

    public const string ExceedsUnshippedCode = "BuyerShipment.ExceedsUnshipped";
    [ErrorMetadata(ExceedsUnshippedCode, Description = "A line exceeds the accepted quantity of its lot that is not shipped yet (MSG-122).",
        Conditions = "The line quantity is above the accepted quantity minus everything already shipped from the lot.",
        Distinctions = "Goods the buyer returned cannot be shipped again.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static Error ExceedsUnshipped(string lotCode) => Error.Validation(ExceedsUnshippedCode, $"The shipped quantity exceeds the unshipped accepted quantity of lot '{lotCode}'.");

    public const string AboveToleranceCode = "BuyerShipment.AboveTolerance";
    [ErrorMetadata(AboveToleranceCode, Description = "The shipment takes an item above its required quantity plus tolerance (MSG-121).",
        Conditions = "The net shipped quantity of an item would exceed Required x (1 + tolerance) and confirmAboveTolerance is not set.",
        Distinctions = "Send the same shipment again with confirmAboveTolerance to record it.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AboveTolerance = Error.Conflict(AboveToleranceCode, "The shipment exceeds the required quantity plus tolerance.");

    public const string DateInvalidCode = "BuyerShipment.DateInvalid";
    [ErrorMetadata(DateInvalidCode, Description = "The shipment or return date is invalid.",
        Conditions = "The date is after today in Vietnam, a shipment date is before one of its lots reached the cooperative, or a return date is before its shipment date.",
        Distinctions = "Today is allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DateInvalid = Error.Validation(DateInvalidCode, "The shipment or return date is invalid.");

    public const string ReturnExceedsShippedCode = "BuyerShipment.ReturnExceedsShipped";
    [ErrorMetadata(ReturnExceedsShippedCode, Description = "The returned quantity exceeds what is left on the shipment line.",
        Conditions = "The returned quantity is above the line quantity minus earlier returns.",
        Distinctions = "Returns are recorded per shipment line.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReturnExceedsShipped = Error.Validation(ReturnExceedsShippedCode, "The returned quantity exceeds the shipment line minus earlier returns.");

    public const string ReturnPeriodEndedCode = "BuyerShipment.ReturnPeriodEnded";
    [ErrorMetadata(ReturnPeriodEndedCode, Description = "The return period of the contract has ended (MSG-125).",
        Conditions = "More than 30 days have passed since the contract was completed or closed short.",
        Distinctions = "Returns are always accepted while the contract is open.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReturnPeriodEnded = Error.Validation(ReturnPeriodEndedCode, "The return period of this contract has ended.");
}
