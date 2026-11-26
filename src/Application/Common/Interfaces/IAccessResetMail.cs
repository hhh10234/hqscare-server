namespace HQSCare.Application.Common.Interfaces;

public interface IAccessResetMail
{
    // Builds the frontend link and sends it; false when SMTP could not accept the message.
    Task<bool> TrySendLinkAsync(string toEmail, string token, CancellationToken ct = default);
}
