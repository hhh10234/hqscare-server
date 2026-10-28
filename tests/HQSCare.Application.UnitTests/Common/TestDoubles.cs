using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakeUserRepository : IUserRepository
{
    public List<User> Users { get; } = [];

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.Id == id && !u.IsDeleted));
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.Username == username && !u.IsDeleted));
    }

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.Email == email && !u.IsDeleted));
    }

    public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.RefreshTokens.Any(rt => rt.TokenHash == tokenHash) && !u.IsDeleted));
    }

    public Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default)
    {
        return Task.FromResult(Users.Any(u => u.Username == username && !u.IsDeleted));
    }

    public Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default)
    {
        return Task.FromResult(Users.Any(u => u.Email == email && !u.IsDeleted));
    }

    public Task AddAsync(User user, CancellationToken ct = default)
    {
        Users.Add(user);
        return Task.CompletedTask;
    }
}

public sealed class FakeMemberOrchardRepository : IMemberOrchardRepository
{
    public List<MemberOrchard> Orchards { get; } = [];

    public Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        LastOriginalRowVersion = originalRowVersion;
        return GetByIdAsync(id, ct);
    }

    public byte[]? LastOriginalRowVersion { get; private set; }

    public Task<MemberOrchard?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Orchards.FirstOrDefault(o => o.OrchardCode == normalizedCode));
    }

    public Task<MemberOrchard?> GetByNameAsync(
        string name, Guid? excludedId = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Orchards.FirstOrDefault(
            o => o.OrchardName == name && o.Id != excludedId));
    }

    public Task AddAsync(MemberOrchard orchard, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Orchards.Add(orchard);
        return Task.CompletedTask;
    }

    public Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Orchards.FirstOrDefault(o => o.Id == id));
    }
}

public sealed class FakePasswordHasher : IPasswordHasher
{
    public Func<string, string, PasswordCheckResult>? CustomVerification { get; set; }

    public string HashPassword(string password) => "hashed_" + password;

    public PasswordCheckResult VerifyHashedPassword(string hashedPassword, string providedPassword)
    {
        if (CustomVerification is not null)
        {
            return CustomVerification(hashedPassword, providedPassword);
        }

        return hashedPassword == "hashed_" + providedPassword
            ? PasswordCheckResult.Success
            : PasswordCheckResult.Failed;
    }
}

public sealed class FakeJwtTokenGenerator : IJwtTokenGenerator
{
    public Guid LastGeneratedSessionId { get; private set; }

    public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user, Guid sessionId = default)
    {
        LastGeneratedSessionId = sessionId;
        return ("test_access_token_" + user.Id, DateTimeOffset.UtcNow.AddMinutes(15));
    }

    public string GenerateRefreshToken() => "raw_refresh_token_" + Guid.NewGuid();

    public string HashRefreshToken(string token) => "hash_" + token;
}

public sealed class FakeCurrentUser(Guid? userId = null, Guid? sessionId = null) : ICurrentUser
{
    public Guid Id => userId ?? throw new InvalidOperationException("User is not authenticated.");

    public Guid? IdOrNull => userId;

    public Guid SessionId { get; set; } = sessionId ?? Guid.NewGuid();
}

public sealed class FakeLoginAttemptService : ILoginAttemptService
{
    public int LockoutMinutes { get; set; } = 15;
    public HashSet<string> LockedUsernames { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> FailCounts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int MaxAttempts { get; set; } = 5;
    public bool LockedByConcurrentRequest { get; set; }

    public Task<bool> IsLockedOutAsync(string normalizedUsername, CancellationToken ct = default)
    {
        return Task.FromResult(LockedUsernames.Contains(normalizedUsername));
    }

    public Task<LoginFailureResult> RecordFailureAsync(string normalizedUsername, CancellationToken ct = default)
    {
        var lockoutEnd = DateTimeOffset.UtcNow.AddMinutes(LockoutMinutes);

        if (LockedUsernames.Contains(normalizedUsername))
        {
            return Task.FromResult(LoginFailureResult.AlreadyLocked(lockoutEnd));
        }

        if (LockedByConcurrentRequest)
        {
            LockedUsernames.Add(normalizedUsername);
            return Task.FromResult(LoginFailureResult.AlreadyLocked(lockoutEnd));
        }

        FailCounts.TryGetValue(normalizedUsername, out var count);
        count++;
        FailCounts[normalizedUsername] = count;

        if (count >= MaxAttempts)
        {
            LockedUsernames.Add(normalizedUsername);
            return Task.FromResult(LoginFailureResult.LockedNow(lockoutEnd));
        }

        return Task.FromResult(LoginFailureResult.Counted());
    }

    public Task ResetAsync(string normalizedUsername, CancellationToken ct = default)
    {
        FailCounts.Remove(normalizedUsername);
        return Task.CompletedTask;
    }
}

public sealed class FakeTokenRevocationService : ITokenRevocationService
{
    public Dictionary<Guid, DateTimeOffset> RevocationCutoffs { get; } = [];
    public Dictionary<(Guid UserId, Guid SessionId), DateTimeOffset> RevokedSessions { get; } = [];

    public Task<bool> IsRevokedAsync(Guid userId, DateTimeOffset tokenCreatedAt, CancellationToken ct = default)
    {
        if (RevocationCutoffs.TryGetValue(userId, out var cutoff))
        {
            return Task.FromResult(tokenCreatedAt <= cutoff);
        }

        return Task.FromResult(false);
    }

    public Task RevokeAllAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct = default)
    {
        RevocationCutoffs[userId] = revokedAt;
        return Task.CompletedTask;
    }

    public Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTimeOffset revokedAt, CancellationToken ct = default)
    {
        RevokedSessions[(userId, sessionId)] = revokedAt;
        return Task.CompletedTask;
    }

    public Task<bool> IsSessionRevokedAsync(Guid userId, Guid sessionId, CancellationToken ct = default)
    {
        return Task.FromResult(RevokedSessions.ContainsKey((userId, sessionId)));
    }

    public Task<bool> IsAccessTokenRevokedAsync(Guid userId, Guid sessionId, long iatMs, CancellationToken ct = default)
    {
        if (RevokedSessions.ContainsKey((userId, sessionId)))
        {
            return Task.FromResult(true);
        }

        if (RevocationCutoffs.TryGetValue(userId, out var cutoff))
        {
            return Task.FromResult(iatMs <= cutoff.ToUnixTimeMilliseconds());
        }

        return Task.FromResult(false);
    }
}

public sealed class FakeDummyHashProvider : IDummyHashProvider
{
    public string DummyHash { get; set; } = "hashed_dummy_hash";
}

public sealed class FakeClientIpProvider(string clientIp = "127.0.0.1") : IClientIpProvider
{
    public string ClientIp { get; set; } = clientIp;
}

