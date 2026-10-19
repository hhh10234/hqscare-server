using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;

namespace HQSCare.Api.ForwardedHeaders;

public sealed class KnownProxiesOptionsValidator(IConfiguration configuration) : IValidateOptions<KnownProxiesOptions>
{
    public ValidateOptionsResult Validate(string? name, KnownProxiesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var section = configuration.GetSection(KnownProxiesOptions.KnownProxiesSectionPath);
        if (section.Value is not null && !section.GetChildren().Any())
        {
            return ValidateOptionsResult.Fail(
                $"Configuration '{KnownProxiesOptions.KnownProxiesSectionPath}' must be configured as a list (e.g. '{KnownProxiesOptions.SectionName}__KnownProxies__0') rather than a scalar value.");
        }

        var failures = new List<string>();

        for (var i = 0; i < options.KnownProxies.Count; i++)
        {
            var proxy = options.KnownProxies[i];
            if (string.IsNullOrWhiteSpace(proxy) ||
                !IPAddress.TryParse(proxy, out var ip) ||
                (ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() != proxy))
            {
                failures.Add($"Configuration '{KnownProxiesOptions.KnownProxiesSectionPath}:{i}' contains invalid IP address '{proxy}'.");
            }
        }

        if (failures.Count > 0)
        {
            return ValidateOptionsResult.Fail(failures);
        }

        return ValidateOptionsResult.Success;
    }
}
