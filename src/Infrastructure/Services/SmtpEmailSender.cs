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
    public async Task SendRecoveryEmailChangeEmailAsync(string toEmail, string code, CancellationToken ct = default)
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
            Subject = "HQSCare Recovery Email Change Verification",
            Body = $"Your recovery email change verification code is {code}. It expires in 10 minutes. If you did not request this change, ignore this email.",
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
