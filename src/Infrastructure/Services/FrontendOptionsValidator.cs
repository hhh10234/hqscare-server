using System.Net;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

public sealed class FrontendOptionsValidator : IValidateOptions<FrontendOptions>
{
    public ValidateOptionsResult Validate(string? name, FrontendOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.BaseUrl))
        {
            return ValidateOptionsResult.Fail("Configuration 'Frontend:BaseUrl' is required.");
        }

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return ValidateOptionsResult.Fail("Configuration 'Frontend:BaseUrl' must be an absolute http(s) URL.");
        }

        // Plain HTTP is accepted only for a loopback host during local development; reset links must not travel over HTTP elsewhere.
        if (uri.Scheme == Uri.UriSchemeHttp && !IsLoopback(uri))
        {
            return ValidateOptionsResult.Fail("Configuration 'Frontend:BaseUrl' must use HTTPS outside a local loopback host.");
        }

        return ValidateOptionsResult.Success;
    }

    private static bool IsLoopback(Uri uri)
        => uri.IsLoopback || (IPAddress.TryParse(uri.Host, out var ip) && IPAddress.IsLoopback(ip));
}
