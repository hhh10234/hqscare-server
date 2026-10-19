using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Security;

public sealed class LockoutOptionsValidator : IValidateOptions<LockoutOptions>
{
    public ValidateOptionsResult Validate(string? name, LockoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (options.MaxFailedAttempts < 1)
        {
            failures.Add("Configuration 'Security:Lockout:MaxFailedAttempts' must be at least 1.");
        }

        if (options.FailureWindowMinutes < 1)
        {
            failures.Add("Configuration 'Security:Lockout:FailureWindowMinutes' must be at least 1.");
        }

        if (options.LockoutMinutes < 1)
        {
            failures.Add("Configuration 'Security:Lockout:LockoutMinutes' must be at least 1.");
        }

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }
}
