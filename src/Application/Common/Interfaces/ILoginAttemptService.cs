namespace HQSCare.Application.Common.Interfaces;

public interface ILoginAttemptService
{
    int LockoutMinutes { get; }

    Task<bool> IsLockedOutAsync(string normalizedEmail, CancellationToken ct = default);

    Task<LoginFailureResult> RecordFailureAsync(string normalizedEmail, CancellationToken ct = default);

    Task ResetAsync(string normalizedEmail, CancellationToken ct = default);
}
