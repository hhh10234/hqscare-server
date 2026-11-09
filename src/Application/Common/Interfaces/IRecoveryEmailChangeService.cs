namespace HQSCare.Application.Common.Interfaces;

public interface IRecoveryEmailChangeService
{
    Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, CancellationToken ct = default);
    Task<bool> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default);
}
