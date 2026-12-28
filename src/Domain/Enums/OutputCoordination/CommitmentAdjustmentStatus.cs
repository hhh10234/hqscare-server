namespace HQSCare.Domain.Enums;

public enum CommitmentAdjustmentStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,

    // The contract ended or the orchard left the commitment before the cooperative decided.
    Cancelled = 4
}
