namespace HQSCare.Api.RateLimiting;

public static class RateLimitPolicyNames
{
    public const string AuthLogin = "auth-login";
    public const string AuthRefreshToken = "auth-refresh";
    public const string AuthPasswordResetRequest = "auth-password-reset-request";
    public const string AuthPasswordResetConfirm = "auth-password-reset-confirm";
    public const string RecoveryEmailRequest = "recovery-email-request";
    public const string RecoveryEmailConfirm = "recovery-email-confirm";
    public const string AccessResetConfirm = "access-reset-confirm";
}
