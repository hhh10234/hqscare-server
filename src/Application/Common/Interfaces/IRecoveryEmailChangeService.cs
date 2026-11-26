namespace HQSCare.Application.Common.Interfaces;

public interface IRecoveryEmailChangeService
{
    // initiatedBy is the representative who started the change for the account; null when the account holder started it.
    Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, Guid? initiatedBy, CancellationToken ct = default);
    Task<EmailChangeVerification> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default);
}

public sealed record EmailChangeVerification(bool IsValid, Guid? InitiatedBy);
