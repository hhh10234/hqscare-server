namespace HQSCare.Application.Common.Interfaces;

public interface ITokenRevocationService
{
    Task<bool> IsRevokedAsync(Guid userId, DateTimeOffset tokenCreatedAt, CancellationToken ct = default);

    Task RevokeAllAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct = default);

    Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTimeOffset revokedAt, CancellationToken ct = default);

    Task<bool> IsSessionRevokedAsync(Guid userId, Guid sessionId, CancellationToken ct = default);

    Task<bool> IsAccessTokenRevokedAsync(Guid userId, Guid sessionId, long iatMs, CancellationToken ct = default);
}
