namespace HQSCare.Application.Common.Interfaces;

public interface ISmtpEmailSender
{
    Task SendPasswordResetEmailAsync(string toEmail, string code, CancellationToken ct = default);
}
