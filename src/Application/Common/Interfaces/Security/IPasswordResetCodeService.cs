using HQSCare.Application.Common.Security;

namespace HQSCare.Application.Common.Interfaces;

public interface IPasswordResetCodeService
{
    Task<bool> TryAcquireCooldownAsync(string normalizedEmail, CancellationToken ct = default);

    Task<bool> SetPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, string codeHash, CancellationToken ct = default);

    Task ClearPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default);

    Task<bool> ActivateCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default);

    Task<PasswordResetVerifyResult> VerifyAndConsumeCodeAsync(string normalizedEmail, string codeHash, CancellationToken ct = default);

    Task<bool> IsGenerationActiveOrConsumedAsync(string normalizedEmail, int generation, CancellationToken ct = default);
}
