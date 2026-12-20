using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

internal sealed class SmtpEmailSender(
    IOptions<SmtpOptions> options,
    ILogger<SmtpEmailSender> logger)
    : ISmtpEmailSender
{
    public async Task SendCampaignPublishedEmailAsync(string toEmail, string campaignName, DateOnly registrationDeadline, CancellationToken ct = default)
    {
        var settings = options.Value;
        using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.EnableSsl };
        if (!string.IsNullOrWhiteSpace(settings.UserName) && !string.IsNullOrWhiteSpace(settings.Password))
        {
            client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        }

        using var message = new MailMessage
        {
            From = new MailAddress(settings.SenderEmail, settings.SenderName),
            Subject = "HQSCare Input Campaign Published",
            Body = FormattableString.Invariant($"Input campaign '{campaignName}' has been published. Registration closes on {registrationDeadline:yyyy-MM-dd} (Vietnam time). Sign in to HQSCare to check the registration start date and review the campaign before submitting demand."),
            IsBodyHtml = false,
            BodyEncoding = Encoding.UTF8
        };
        message.To.Add(toEmail);
        await client.SendMailAsync(message, ct);
    }

    public Task SendRecoveryEmailChangeEmailAsync(string toEmail, string code, CancellationToken ct = default)
        => SendPlainTextAsync(
            toEmail,
            "HQSCare Recovery Email Change Verification",
            $"Your recovery email change verification code is {code}. It expires in 10 minutes. If you did not request this change, ignore this email.",
            ct);

    public Task SendEmailVerificationEmailAsync(string toEmail, string code, CancellationToken ct = default)
        => SendPlainTextAsync(
            toEmail,
            "HQSCare Email Verification",
            $"Your email verification code is {code}. It expires in 10 minutes. If you did not request this verification, ignore this email.",
            ct);

    public Task SendAccessResetLinkEmailAsync(string toEmail, string link, CancellationToken ct = default)
        => SendPlainTextAsync(
            toEmail,
            "HQSCare Account Access Reset",
            $"A cooperative representative started an access reset for your HQSCare account. Set a new password within 30 minutes using this one-time link: {link} . If you did not ask for this, contact your cooperative.",
            ct);

    private async Task SendPlainTextAsync(string toEmail, string subject, string body, CancellationToken ct)
    {
        var settings = options.Value;
        using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.EnableSsl };
        if (!string.IsNullOrWhiteSpace(settings.UserName) && !string.IsNullOrWhiteSpace(settings.Password))
        {
            client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        }

        using var message = new MailMessage
        {
            From = new MailAddress(settings.SenderEmail, settings.SenderName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false
        };
        message.To.Add(toEmail);
        await client.SendMailAsync(message, ct);
    }

    public async Task SendPasswordResetEmailAsync(string toEmail, string code, CancellationToken ct = default)
    {
        var settings = options.Value;

        using var client = new SmtpClient(settings.Host, settings.Port)
        {
            EnableSsl = settings.EnableSsl
        };

        if (!string.IsNullOrWhiteSpace(settings.UserName) && !string.IsNullOrWhiteSpace(settings.Password))
        {
            client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        }

        var htmlBody = PasswordResetEmailTemplate.RenderHtml(code);
        var plainTextBody = PasswordResetEmailTemplate.RenderPlainText(code);

        using var message = new MailMessage
        {
            From = new MailAddress(settings.SenderEmail, settings.SenderName),
            Subject = "HQSCare Password Reset Verification Code",
            Body = htmlBody,
            IsBodyHtml = true
        };

        var plainTextView = AlternateView.CreateAlternateViewFromString(plainTextBody, Encoding.UTF8, MediaTypeNames.Text.Plain);
        var htmlView = AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, MediaTypeNames.Text.Html);
        message.AlternateViews.Add(plainTextView);
        message.AlternateViews.Add(htmlView);

        message.To.Add(toEmail);

        try
        {
            await client.SendMailAsync(message, ct);
            logger.LogInformation("Password reset email sent successfully via SMTP.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send password reset email via SMTP.");
            throw;
        }
    }
}
