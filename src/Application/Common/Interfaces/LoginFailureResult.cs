namespace HQSCare.Application.Common.Interfaces;

public readonly record struct LoginFailureResult(LoginFailureOutcome Outcome, DateTimeOffset LockoutEnd)
{
    public static LoginFailureResult Counted() => new(LoginFailureOutcome.Counted, default);

    public static LoginFailureResult LockedNow(DateTimeOffset lockoutEnd) => new(LoginFailureOutcome.LockedNow, lockoutEnd);

    public static LoginFailureResult AlreadyLocked(DateTimeOffset lockoutEnd) => new(LoginFailureOutcome.AlreadyLocked, lockoutEnd);
}
