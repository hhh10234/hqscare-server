using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Security;

public sealed class SecurityOperationOptionsValidator : IValidateOptions<SecurityOperationOptions>
{
    public ValidateOptionsResult Validate(string? name, SecurityOperationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.ReceiptTtlDays is < 1 or > 30)
        {
            failures.Add("Configuration 'Security:Operations:ReceiptTtlDays' must be between 1 and 30.");
        }

        if (options.CompletionBudgetSeconds is < 2 or > 60)
        {
            failures.Add("Configuration 'Security:Operations:CompletionBudgetSeconds' must be between 2 and 60.");
        }

        if (options.SqlCommandTimeoutSeconds < 1 || options.SqlCommandTimeoutSeconds >= options.CompletionBudgetSeconds)
        {
            failures.Add("Configuration 'Security:Operations:SqlCommandTimeoutSeconds' must be positive and below CompletionBudgetSeconds.");
        }

        if (options.ScanIntervalSeconds is < 1 or > 3600)
        {
            failures.Add("Configuration 'Security:Operations:ScanIntervalSeconds' must be between 1 and 3600.");
        }

        if (options.BatchSize is < 1 or > 200)
        {
            failures.Add("Configuration 'Security:Operations:BatchSize' must be between 1 and 200.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
