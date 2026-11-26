using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisRecoveryEmailChangeService(
    RedisEmailCodeChallengeStore challenges,
    ISmtpEmailSender emailSender) : IRecoveryEmailChangeService
{
    private const string _purpose = "emailchange";

    public Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, Guid? initiatedBy, CancellationToken ct = default)
        => challenges.TrySendCodeAsync(_purpose, actorId, email, rowVersion,
            (code, token) => emailSender.SendRecoveryEmailChangeEmailAsync(email, code, token), ct, initiatedBy);

    public async Task<EmailChangeVerification> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default)
    {
        var (isValid, initiatedBy) = await challenges.VerifyAndConsumeAsync(_purpose, actorId, email, rowVersion, code, ct);
        return new EmailChangeVerification(isValid, initiatedBy);
    }
}
