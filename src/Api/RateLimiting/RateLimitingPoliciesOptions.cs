namespace HQSCare.Api.RateLimiting;

public sealed class RateLimitingPoliciesOptions
{
    public RateLimitPolicyOptions Login { get; set; } = new() { PermitLimit = 30, WindowSeconds = 60 };

    public RateLimitPolicyOptions RefreshToken { get; set; } = new() { PermitLimit = 60, WindowSeconds = 60 };

    public RateLimitPolicyOptions PasswordResetRequest { get; set; } = new() { PermitLimit = 5, WindowSeconds = 60 };

    public RateLimitPolicyOptions PasswordResetConfirm { get; set; } = new() { PermitLimit = 10, WindowSeconds = 60 };

    public RateLimitPolicyOptions RecoveryEmailRequest { get; set; } = new() { PermitLimit = 5, WindowSeconds = 60 };

    public RateLimitPolicyOptions RecoveryEmailConfirm { get; set; } = new() { PermitLimit = 10, WindowSeconds = 60 };

    public RateLimitPolicyOptions AccessResetConfirm { get; set; } = new() { PermitLimit = 10, WindowSeconds = 60 };
}
