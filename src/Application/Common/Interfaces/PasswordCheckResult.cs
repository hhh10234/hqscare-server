namespace HQSCare.Application.Common.Interfaces;

public enum PasswordCheckResult
{
    Failed = 0,
    Success = 1,
    SuccessRehashNeeded = 2
}
