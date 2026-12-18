using HQSCare.Application.Common.Security;

namespace HQSCare.Application.Common.Interfaces;

public interface ILoginAttemptService
{
    int LockoutMinutes { get; }

    Task<bool> IsLockedOutAsync(string normalizedUsername, CancellationToken ct = default);

    Task<LoginFailureResult> RecordFailureAsync(string normalizedUsername, CancellationToken ct = default);

    Task ResetAsync(string normalizedUsername, CancellationToken ct = default);

    Task<bool> TryUnlockAsync(string normalizedUsername, CancellationToken ct = default);
}
