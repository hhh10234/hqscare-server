using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

// AMENDMENT-v0.8 B1-B3: closing registration and the orchard's answer to an allocation or supplementary request.
public static class OfferResponseErrors
{
    public const string RegistrationOpenCode = "ContractAllocation.RegistrationOpen";
    [ErrorMetadata(RegistrationOpenCode, Description = "Registration of the supply request is still open (MSG-109).",
        Conditions = "Previewing or applying an allocation for a supply request item whose response deadline has not passed while the request has not closed registration.",
        Distinctions = "Close registration first or wait until the response deadline has passed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RegistrationOpen = Error.Validation(RegistrationOpenCode, "Registration of the supply request is still open.");

    public const string OrchardNotAvailableCode = "MemberOrchard.NotAvailableForSupply";
    [ErrorMetadata(OrchardNotAvailableCode, Description = "The orchard or its owner's account is inactive, so nobody can answer.",
        Conditions = "Raising an allocation or sending a supplementary request to an orchard that is inactive, has no owner, or whose owner's account is deactivated.",
        Distinctions = "Lowering an allocation of such an orchard is still allowed.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardNotAvailable = Error.Conflict(OrchardNotAvailableCode, "The orchard or its owner's account is inactive, so nobody can answer.");

    public const string RegistrationAlreadyClosedCode = "OrchardSupplyRequest.RegistrationAlreadyClosed";
    [ErrorMetadata(RegistrationAlreadyClosedCode, Description = "Registration of the supply request is already closed.",
        Conditions = "Closing registration twice.", Distinctions = "The request itself stays published.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RegistrationAlreadyClosed = Error.Conflict(RegistrationAlreadyClosedCode, "Registration of the supply request is already closed.");

    public const string NotPendingCode = "ContractAllocation.ResponseNotPending";
    [ErrorMetadata(NotPendingCode, Description = "The offer is not awaiting the orchard's answer.",
        Conditions = "Accepting or declining an allocation or supplementary request that is already accepted or declined.",
        Distinctions = "A new or increased allocation asks for a new answer.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotPending = Error.Conflict(NotPendingCode, "The offer is not awaiting the orchard's answer.");

    public const string ResponsePeriodEndedCode = "ContractAllocation.ResponsePeriodEnded";
    [ErrorMetadata(ResponsePeriodEndedCode, Description = "The response period has ended (MSG-112).",
        Conditions = "Answering an allocation or supplementary request after its response deadline (Vietnam date).",
        Distinctions = "The offer stays pending; the cooperative may allocate it again.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponsePeriodEnded = Error.Validation(ResponsePeriodEndedCode, "The response period has ended.");

    public const string DeclineReasonRequiredCode = "ContractAllocation.DeclineReasonRequired";
    [ErrorMetadata(DeclineReasonRequiredCode, Description = "Declining requires a reason of at most 500 characters.",
        Conditions = "Decline without a reason or with a reason longer than 500 characters.", Distinctions = "Accepting needs no reason.",
        DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeclineReasonRequired = Error.Validation(DeclineReasonRequiredCode, "Declining requires a reason of at most 500 characters.");

    public const string AllocationNotAcceptedCode = "DeliveryLot.AllocationNotAccepted";
    [ErrorMetadata(AllocationNotAcceptedCode, Description = "The orchard has not accepted an allocation for this item.",
        Conditions = "Creating a lot outside a supplementary request while the orchard's accepted allocation quantity is zero.",
        Distinctions = "Accept the allocation first; delivering above the accepted quantity still uses confirmAboveAllocation.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AllocationNotAccepted = Error.Conflict(AllocationNotAcceptedCode, "The orchard has not accepted an allocation for this item.");

    public const string SupplementaryNotAcceptedCode = "DeliveryLot.SupplementaryNotAccepted";
    [ErrorMetadata(SupplementaryNotAcceptedCode, Description = "The orchard has not accepted this supplementary request.",
        Conditions = "Creating a lot for a supplementary request that is pending or declined.", Distinctions = "Accept the supplementary request first.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SupplementaryNotAccepted = Error.Conflict(SupplementaryNotAcceptedCode, "The orchard has not accepted this supplementary request.");

    public const string CommitmentRegistrationClosedCode = "OutputCommitment.RegistrationClosed";
    [ErrorMetadata(CommitmentRegistrationClosedCode, Description = "Registration of the supply request is closed.",
        Conditions = "Submitting a commitment or changing a committed quantity after the cooperative closed registration.",
        Distinctions = "Reconfirming changed terms is still allowed (F5).", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CommitmentRegistrationClosed = Error.Conflict(CommitmentRegistrationClosedCode, "Registration of the supply request is closed.");

    public const string CommitmentAllocationAcceptedCode = "OutputCommitment.AllocationAccepted";
    [ErrorMetadata(CommitmentAllocationAcceptedCode, Description = "The orchard has accepted an allocation for this item; request an adjustment instead.",
        Conditions = "Revising or withdrawing a commitment whose orchard has an accepted allocation quantity above zero.",
        Distinctions = "Use the commitment adjustment request.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CommitmentAllocationAccepted = Error.Conflict(CommitmentAllocationAcceptedCode, "The orchard has accepted an allocation for this item; request an adjustment instead.");
}
