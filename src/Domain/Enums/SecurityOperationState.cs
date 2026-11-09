namespace HQSCare.Domain.Enums;

public enum SecurityOperationState
{
    NotRequired = 0,
    IntentRecorded = 1,
    DispatchStarted = 2,
    Applied = 3,
    NoChange = 4,
    Rejected = 5,
    Unknown = 6
}
