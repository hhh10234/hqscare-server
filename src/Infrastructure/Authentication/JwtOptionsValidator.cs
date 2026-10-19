using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Authentication;

public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        var keyStatus = JwtKeyHelper.TryDecodeKey(options.Key, out _);
        switch (keyStatus)
        {
            case JwtKeyDecodeStatus.Missing:
                failures.Add("Configuration 'Jwt:Key' is required.");
                break;
            case JwtKeyDecodeStatus.InvalidBase64:
                failures.Add("Configuration 'Jwt:Key' must be a valid base64-encoded string.");
                break;
            case JwtKeyDecodeStatus.TooShort:
                failures.Add("Configuration 'Jwt:Key' must decode to at least 256 bits (32 bytes).");
                break;
            case JwtKeyDecodeStatus.Success:
                break;
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("Configuration 'Jwt:Issuer' is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Configuration 'Jwt:Audience' is required.");
        }

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }
}
