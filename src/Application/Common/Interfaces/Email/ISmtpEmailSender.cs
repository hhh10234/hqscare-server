namespace HQSCare.Application.Common.Interfaces;

public interface ISmtpEmailSender
{
    Task SendPasswordResetEmailAsync(string toEmail, string code, CancellationToken ct = default);
    Task SendRecoveryEmailChangeEmailAsync(string toEmail, string code, CancellationToken ct = default);
    Task SendEmailVerificationEmailAsync(string toEmail, string code, CancellationToken ct = default);
    Task SendAccessResetLinkEmailAsync(string toEmail, string link, CancellationToken ct = default);
    Task SendCampaignPublishedEmailAsync(string toEmail, string campaignName, DateOnly registrationDeadline, CancellationToken ct = default);
}
