namespace HQSCare.Application.Common.Interfaces;

public enum PasswordResetVerifyResult
{
    Success = 1,
    InvalidCode = 2,
    Exhausted = 3,
    NotFoundOrExpired = 4
}
