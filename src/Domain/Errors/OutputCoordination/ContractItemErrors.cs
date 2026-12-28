using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class ContractItemErrors
{
    public const string NotFoundCode = "ContractItem.NotFound";
    public const string QualityCriteriaRequiredCode = "ContractItem.QualityCriteriaRequired";
    public const string RequiredBelowAcceptedCode = "ContractItem.RequiredBelowAccepted";
    public const string InUseCode = "ContractItem.InUse";

    [ErrorMetadata(RequiredBelowAcceptedCode,
        Description = "The required quantity cannot be below the quantity already accepted for the contract item (MSG-96).",
        Conditions = "An amended contract item has a required quantity lower than the accepted quantity of its inspected lots.",
        Distinctions = "Raised by contract amendment only; cancelled lots and rejected quantities are not counted. The detail names the contract item and its accepted quantity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error RequiredBelowAccepted(Guid contractItemId, decimal accepted) =>
        Error.Validation(RequiredBelowAcceptedCode, string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"The required quantity of contract item '{contractItemId}' cannot be below the accepted quantity {accepted:0.####}."));

    [ErrorMetadata(
        Description = "The contract item is already used by supply request items or supplementary requests (MSG-14).",
        Conditions = "An amendment removes such an item, changes its fruit type, variety or unit, or moves its delivery deadline before a supply request item's delivery deadline.",
        Distinctions = "Quality criteria, grade, price, required quantity and a later deadline remain amendable.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InUse =
        Error.Conflict(InUseCode, "The contract item is already in use and cannot be changed this way.");

    [ErrorMetadata(NotFoundCode,
        Description = "The contract item was not found.",
        Conditions = "The specified contract item identifier does not exist.",
        Distinctions = "Distinct from output contract header errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Contract item with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Quality criteria is mandatory and cannot be empty.",
        Conditions = "Contract item quality criteria is null, empty, or whitespace.",
        Distinctions = "Enforces non-empty quality specifications per SPEC FE-02:156.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QualityCriteriaRequired =
        Error.Validation(QualityCriteriaRequiredCode, "Quality criteria is mandatory for contract items.");

    public const string ScheduleQuantityMismatchCode = "ContractItem.ScheduleQuantityMismatch";
    [ErrorMetadata(ScheduleQuantityMismatchCode, Description = "The tranche quantities do not add up to the required quantity (MSG-134).",
        Conditions = "The sum of the tranches differs from the required quantity of the contract item.",
        Distinctions = "An empty schedule is allowed and means one delivery.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ScheduleQuantityMismatch = Error.Validation(ScheduleQuantityMismatchCode, "The tranche quantities must add up to the required quantity.");

    public const string ScheduleDeadlineInvalidCode = "ContractItem.ScheduleDeadlineInvalid";
    [ErrorMetadata(ScheduleDeadlineInvalidCode, Description = "The tranche deadlines are invalid.",
        Conditions = "Deadlines are not strictly increasing, or the last one is after the delivery deadline of the item.",
        Distinctions = "Quantities are reported by ContractItem.ScheduleQuantityMismatch.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ScheduleDeadlineInvalid = Error.Validation(ScheduleDeadlineInvalidCode, "Tranche deadlines must increase and not pass the delivery deadline of the item.");

    public const string ScheduleDeadlineInPastCode = "ContractItem.ScheduleDeadlineInPast";
    [ErrorMetadata(ScheduleDeadlineInPastCode, Description = "A new tranche deadline is in the past.",
        Conditions = "A new tranche, or a tranche whose deadline changes, is due before today in Vietnam.",
        Distinctions = "A tranche that is already late can stay unchanged.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ScheduleDeadlineInPast = Error.Validation(ScheduleDeadlineInPastCode, "A new tranche deadline must not be in the past.");

    public const string TrancheLockedCode = "ContractItem.TrancheLocked";
    [ErrorMetadata(TrancheLockedCode, Description = "A tranche that is already shipped in full cannot be changed (MSG-135).",
        Conditions = "The new schedule changes or removes a tranche covered by the net shipped quantity.",
        Distinctions = "Later tranches stay editable.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TrancheLocked = Error.Conflict(TrancheLockedCode, "A tranche that is already shipped in full cannot be changed.");
}
