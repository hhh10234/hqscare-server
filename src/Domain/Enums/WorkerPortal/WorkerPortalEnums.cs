namespace HQSCare.Domain.Enums;

public enum WorkerPortalPurpose
{
    WorkerJoin = 1,
    WorkerRecovery = 2,
    WorkerTask = 3
}

public enum WorkerSessionState
{
    Active = 1,
    Consumed = 2,
    Revoked = 3,
    Expired = 4,
    Invalidated = 5
}

public enum WorkerAttemptMode
{
    Join = 1,
    ExplicitRejoin = 2
}

public enum WorkerOutcomeKind
{
    SessionCommitted = 1,
    RecoveryPending = 2
}

public enum WorkerSeatClass
{
    Public = 1,
    OwnerReserved = 2
}

public enum WorkerRejoinRequestState
{
    Pending = 1,
    Approved = 2,
    Denied = 3,
    Redeemed = 4,
    Expired = 5,
    Invalidated = 6
}

public enum WorkerReservationState
{
    Reserved = 1,
    Consumed = 2,
    Expired = 3,
    Invalidated = 4
}
