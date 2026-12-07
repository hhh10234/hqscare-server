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
}
