using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

internal sealed class AccessResetMail(
    ISmtpEmailSender emailSender,
    IOptions<FrontendOptions> frontend,
    ILogger<AccessResetMail> logger) : IAccessResetMail
{
    public async Task<bool> TrySendLinkAsync(string toEmail, string token, CancellationToken ct = default)
    {
        var link = $"{frontend.Value.BaseUrl.TrimEnd('/')}/auth/reset-access?token={Uri.EscapeDataString(token)}";
        try
        {
            await emailSender.SendAccessResetLinkEmailAsync(toEmail, link, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Adapter boundary: any delivery failure becomes a 503 without side effects (DELTA-UC007-009 §5); the link is never logged.
            logger.LogWarning(ex, "Access reset email could not be delivered.");
            return false;
        }
    }
}
