using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisEmailVerificationService(
    RedisEmailCodeChallengeStore challenges,
    ISmtpEmailSender emailSender) : IEmailVerificationService
{
    // Separate key from email change so verifying the current mailbox never replaces a pending change challenge.
    private const string _purpose = "emailverify";

    public Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, CancellationToken ct = default)
        => challenges.TrySendCodeAsync(_purpose, actorId, email, rowVersion,
            (code, token) => emailSender.SendEmailVerificationEmailAsync(email, code, token), ct);

    public async Task<bool> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default)
        => (await challenges.VerifyAndConsumeAsync(_purpose, actorId, email, rowVersion, code, ct)).IsValid;
}
