using HQSCare.Application.Common.Models;
using Microsoft.Extensions.Options;

namespace HQSCare.Application.Common.Validation;

public sealed class TokenOptionsValidator : IValidateOptions<TokenOptions>
{
    public ValidateOptionsResult Validate(string? name, TokenOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (options.AccessTokenMinutes is < 1 or > 60)
        {
            failures.Add("Configuration 'Auth:Tokens:AccessTokenMinutes' must be between 1 and 60.");
        }

        if (options.RefreshTokenDays is < 1 or > 30)
        {
            failures.Add("Configuration 'Auth:Tokens:RefreshTokenDays' must be between 1 and 30.");
        }

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }
}
