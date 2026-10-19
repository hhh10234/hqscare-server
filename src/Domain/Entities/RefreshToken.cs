using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class RefreshToken : BaseEntity
{
    private RefreshToken()
    {
    }

    private RefreshToken(
        Guid id,
        Guid sessionId,
        Guid userId,
        string tokenHash,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt)
        : base(id)
    {
        SessionId = sessionId;
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        CreatedAt = createdAt;
    }

    public Guid SessionId { get; private set; }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? ReplacedByTokenHash { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public bool IsExpired(DateTimeOffset utcNow) => utcNow >= ExpiresAt;

    public bool IsRevoked => RevokedAt is not null;

    public static RefreshToken Create(
        Guid userId,
        string tokenHash,
        DateTimeOffset expiresAt,
        DateTimeOffset createdAt,
        Guid sessionId)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("SessionId cannot be empty.", nameof(sessionId));
        }

        return new RefreshToken(
            Guid.Empty,
            sessionId,
            userId,
            tokenHash,
            expiresAt,
            createdAt);
    }

    public void Revoke(DateTimeOffset utcNow, string? replacedByTokenHash = null)
    {
        RevokedAt = utcNow;
        ReplacedByTokenHash = replacedByTokenHash;
    }
}
