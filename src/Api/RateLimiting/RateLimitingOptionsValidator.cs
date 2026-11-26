using Microsoft.Extensions.Options;

namespace HQSCare.Api.RateLimiting;

public sealed class RateLimitingOptionsValidator : IValidateOptions<RateLimitingOptions>
{
    public ValidateOptionsResult Validate(string? name, RateLimitingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Policies is null)
        {
            return ValidateOptionsResult.Fail("Configuration 'RateLimiting:Policies' is required.");
        }

        var failures = new List<string>();

        ValidatePolicy(failures, "RateLimiting:Policies:Login", options.Policies.Login);
        ValidatePolicy(failures, "RateLimiting:Policies:RefreshToken", options.Policies.RefreshToken);
        ValidatePolicy(failures, "RateLimiting:Policies:PasswordResetRequest", options.Policies.PasswordResetRequest);
        ValidatePolicy(failures, "RateLimiting:Policies:PasswordResetConfirm", options.Policies.PasswordResetConfirm);
        ValidatePolicy(failures, "RateLimiting:Policies:RecoveryEmailRequest", options.Policies.RecoveryEmailRequest);
        ValidatePolicy(failures, "RateLimiting:Policies:RecoveryEmailConfirm", options.Policies.RecoveryEmailConfirm);
        ValidatePolicy(failures, "RateLimiting:Policies:AccessResetConfirm", options.Policies.AccessResetConfirm);

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }

    private static void ValidatePolicy(List<string> failures, string prefix, RateLimitPolicyOptions? policy)
    {
        if (policy is null)
        {
            failures.Add($"Configuration '{prefix}' is required.");
            return;
        }

        if (policy.PermitLimit < 1)
        {
            failures.Add($"Configuration '{prefix}:PermitLimit' must be at least 1.");
        }

        if (policy.WindowSeconds < 1)
        {
            failures.Add($"Configuration '{prefix}:WindowSeconds' must be at least 1.");
        }
    }
}
