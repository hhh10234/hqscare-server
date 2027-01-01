using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OutputCommitmentErrors
{
    public const string QuantityPrecisionInvalidCode = "OutputCommitment.QuantityPrecisionInvalid";
    [ErrorMetadata(Description = "Committed quantity is out of range or has too many decimals.", Conditions = "Quantity exceeds 99999999999999.9999 or has more than three fractional digits.",
        Distinctions = "No rounding or partial mutation; nonpositive quantities use QuantityMustBePositive.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityPrecisionInvalid = Error.Validation(QuantityPrecisionInvalidCode, "Committed quantity is out of range or has more than three decimals.");
    public const string AlreadyCommittedCode = "OutputCommitment.AlreadyCommitted";
    [ErrorMetadata(Description = "An active commitment already exists for this orchard and supply item.", Conditions = "The filtered active-pair unique index rejects a duplicate.",
        Distinctions = "Withdrawn records do not block a new submission.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyCommitted = Error.Conflict(AlreadyCommittedCode, "An active commitment already exists for this orchard and supply item.");

    public const string AlreadyWithdrawnCode = "OutputCommitment.AlreadyWithdrawn";
    [ErrorMetadata(Description = "The commitment has already been withdrawn.", Conditions = "Revising or withdrawing a historical withdrawn commitment.",
        Distinctions = "A new submission creates a new record; historical IDs are never reactivated.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyWithdrawn = Error.Validation(AlreadyWithdrawnCode, "The commitment has already been withdrawn.");

    public const string NotFoundCode = "OutputCommitment.NotFound";
    public const string ResponseDeadlineExpiredCode = "OutputCommitment.ResponseDeadlineExpired";
    public const string QuantityMustBePositiveCode = "OutputCommitment.QuantityMustBePositive";

    [ErrorMetadata(NotFoundCode,
        Description = "The output commitment was not found.",
        Conditions = "The specified output commitment identifier does not exist or does not belong to the orchard.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Output commitment with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Response deadline for this supply request item has expired.",
        Conditions = "Submitting, revising, or withdrawing a commitment after ResponseDeadline.",
        Distinctions = "Enforces response window guard per SPEC FE-02:157.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseDeadlineExpired =
        Error.Validation(ResponseDeadlineExpiredCode, "The response deadline for this supply request item has expired.");

    [ErrorMetadata(
        Description = "Committed quantity must be greater than zero.",
        Conditions = "Committed quantity is less than or equal to zero.",
        Distinctions = "Enforces strictly positive committed volume.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityMustBePositive =
        Error.Validation(QuantityMustBePositiveCode, "Committed quantity must be greater than zero.");

    public const string SupplyRequestClosedCode = "OutputCommitment.SupplyRequestClosed";

    [ErrorMetadata(
        Description = "The supply request is closed.",
        Conditions = "Committing, revising or withdrawing on an item of a Closed supply request (MSG-82).",
        Distinctions = "Checked after the contract status; an expired response deadline keeps ResponseDeadlineExpired.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SupplyRequestClosed =
        Error.Validation(SupplyRequestClosedCode, "The supply request has been closed and no longer accepts commitment changes.");

    public const string TermsChangedCode = "OutputCommitment.TermsChanged";
    [ErrorMetadata(Description = "The supply terms changed after the orchard owner loaded them.",
        Conditions = "Submitting, revising or reconfirming with a termsVersion other than the item's current terms version (GBR-132, MSG-97).",
        Distinctions = "Checked after the row version and withdrawal state; nothing is written and the client reloads the current terms.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TermsChanged =
        Error.Conflict(TermsChangedCode, "The supply terms have changed; review the current terms and submit again.");

    public const string NoReconfirmationNeededCode = "OutputCommitment.NoReconfirmationNeeded";
    [ErrorMetadata(Description = "The commitment already follows the current supply terms.",
        Conditions = "Reconfirming a commitment whose accepted terms version equals the item's current terms version.",
        Distinctions = "A stale termsVersion returns TermsChanged first; use revise to change the quantity of a current commitment.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoReconfirmationNeeded =
        Error.Conflict(NoReconfirmationNeededCode, "The commitment already follows the current supply terms.");

    public const string AboveExpectedYieldCode = "OutputCommitment.AboveExpectedYield";
    [ErrorMetadata(AboveExpectedYieldCode, Description = "The commitments exceed the remaining expected yield (MSG-132).",
        Conditions = "The orchard has recorded an expected yield for this fruit and variety, and the undelivered commitments including this one are above what is left of it.",
        Distinctions = "Send the same request again with confirmAboveExpectedYield; an orchard without an expected yield is never asked.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AboveExpectedYield = Error.Conflict(AboveExpectedYieldCode, "The commitments exceed the remaining expected yield of the orchard.");
}
