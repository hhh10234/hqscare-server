using HQSCare.Application.Common.Models;
using Microsoft.Extensions.Options;

namespace HQSCare.Application.Common.Validation;

public sealed class RequestLoggingOptionsValidator : IValidateOptions<RequestLoggingOptions>
{
    public ValidateOptionsResult Validate(string? name, RequestLoggingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (options.SlowRequestThresholdMilliseconds < 1)
        {
            failures.Add("Configuration 'RequestLogging:SlowRequestThresholdMilliseconds' must be at least 1.");
        }

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }
}
