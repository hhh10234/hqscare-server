namespace HQSCare.Application.Common.Security;

public enum LoginFailureOutcome : byte
{
    Counted = 0,
    LockedNow = 1,
    AlreadyLocked = 2
}
