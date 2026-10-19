namespace HQSCare.Api.RateLimiting;

public sealed class RateLimitingPoliciesOptions
{
    public RateLimitPolicyOptions Login { get; set; } = new() { PermitLimit = 30, WindowSeconds = 60 };

    public RateLimitPolicyOptions RefreshToken { get; set; } = new() { PermitLimit = 60, WindowSeconds = 60 };

    public RateLimitPolicyOptions Register { get; set; } = new() { PermitLimit = 20, WindowSeconds = 60 };
}
