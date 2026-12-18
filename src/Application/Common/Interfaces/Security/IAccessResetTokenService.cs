namespace HQSCare.Application.Common.Interfaces;

// One reset challenge per account; only the token hash is stored.
public interface IAccessResetTokenService
{
    Task IssueAsync(Guid userId, string tokenHash, string binding, CancellationToken ct = default);
    Task ActivateAsync(Guid userId, string tokenHash, CancellationToken ct = default);
    Task DiscardAsync(Guid userId, string tokenHash, CancellationToken ct = default);
    Task<string?> FindActiveBindingAsync(Guid userId, string tokenHash, CancellationToken ct = default);
    Task<bool> TryConsumeAsync(Guid userId, string tokenHash, CancellationToken ct = default);
}
