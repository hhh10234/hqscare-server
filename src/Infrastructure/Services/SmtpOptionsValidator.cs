using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

public sealed class SmtpOptionsValidator : IValidateOptions<SmtpOptions>
{
    public ValidateOptionsResult Validate(string? name, SmtpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add("Configuration 'Smtp:Host' is required.");
        }

        if (options.Port < 1 || options.Port > 65535)
        {
            failures.Add("Configuration 'Smtp:Port' must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(options.SenderEmail))
        {
            failures.Add("Configuration 'Smtp:SenderEmail' is required.");
        }

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }
}
