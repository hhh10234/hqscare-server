namespace HQSCare.Api.RateLimiting;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public RateLimitingPoliciesOptions Policies { get; set; } = new();
}
