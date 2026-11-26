using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HQSCare.Infrastructure.Security;

/// <summary>
/// Issues, materializes, and validates segregated Worker Portal JWTs (WorkerJoin 5m, WorkerRecovery 15m, WorkerTask 8h)
/// with strict alg=HS256, ClockSkew=Zero, retiring key windows, and emergency kid revocation.
/// </summary>
internal sealed class WorkerTokenService(
    IOptions<WorkerJwtOptions> options,
    TimeProvider timeProvider) : IWorkerTokenIssuer
{
    public WorkerIssuedToken IssueWorkerJoinToken(Guid sessionId, Guid taskId, int generation, string restoreEpoch)
    {
        var scheme = options.Value.WorkerJoin;
        return IssueWorkerJoinTokenWithKid(sessionId, taskId, generation, restoreEpoch, scheme.ActiveKid);
    }

    public WorkerIssuedToken IssueWorkerJoinTokenWithKid(
        Guid sessionId,
        Guid taskId,
        int generation,
        string restoreEpoch,
        string kid)
    {
        var scheme = options.Value.WorkerJoin;
        var issuedAt = timeProvider.GetUtcNow();
        var expiresAt = ComputeExpiresAt(issuedAt, scheme, TimeSpan.FromMinutes(5));
        var jti = Guid.NewGuid();

        var claims = BuildBaseClaims(sessionId, taskId, generation, WorkerPortalSchemes.WorkerJoin, restoreEpoch, jti, issuedAt);
        var token = WriteSignedToken(WorkerPortalSchemes.WorkerJoin, scheme, kid, claims, issuedAt, expiresAt);
        return new WorkerIssuedToken(token, expiresAt, kid, jti);
    }

    public WorkerIssuedToken IssueWorkerRecoveryToken(
        Guid sessionId,
        Guid requestId,
        Guid taskId,
        int generation,
        string restoreEpoch)
    {
        var scheme = options.Value.WorkerRecovery;
        var issuedAt = timeProvider.GetUtcNow();
        var expiresAt = ComputeExpiresAt(issuedAt, scheme, TimeSpan.FromMinutes(15));
        var jti = Guid.NewGuid();
        return MaterializeWorkerRecoveryToken(
            sessionId,
            requestId,
            taskId,
            generation,
            restoreEpoch,
            scheme.ActiveKid,
            jti,
            issuedAt,
            expiresAt);
    }

    public WorkerIssuedToken MaterializeWorkerRecoveryToken(
        Guid sessionId,
        Guid requestId,
        Guid taskId,
        int generation,
        string restoreEpoch,
        string kid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        if (!CanReplayKid(WorkerPortalSchemes.WorkerRecovery, kid))
        {
            throw new SecurityTokenException($"Signing key '{kid}' is no longer eligible for WorkerRecovery replay.");
        }

        var scheme = options.Value.WorkerRecovery;
        var claims = BuildBaseClaims(sessionId, taskId, generation, WorkerPortalSchemes.WorkerRecovery, restoreEpoch, jti, issuedAt);
        claims.Add(new Claim("requestId", requestId.ToString()));

        var token = WriteSignedToken(WorkerPortalSchemes.WorkerRecovery, scheme, kid, claims, issuedAt, expiresAt);
        return new WorkerIssuedToken(token, expiresAt, kid, jti);
    }

    public WorkerIssuedToken IssueWorkerTaskToken(
        Guid workerId,
        Guid sessionId,
        Guid taskId,
        int generation,
        string restoreEpoch)
    {
        var scheme = options.Value.WorkerTask;
        return IssueWorkerTaskTokenWithKid(workerId, sessionId, taskId, generation, restoreEpoch, scheme.ActiveKid);
    }

    public WorkerIssuedToken IssueWorkerTaskTokenWithKid(
        Guid workerId,
        Guid sessionId,
        Guid taskId,
        int generation,
        string restoreEpoch,
        string kid)
    {
        var scheme = options.Value.WorkerTask;
        var issuedAt = timeProvider.GetUtcNow();
        var expiresAt = ComputeExpiresAt(issuedAt, scheme, TimeSpan.FromHours(8));
        var jti = Guid.NewGuid();
        return MaterializeWorkerTaskToken(
            workerId,
            sessionId,
            taskId,
            generation,
            restoreEpoch,
            kid,
            jti,
            issuedAt,
            expiresAt);
    }

    public WorkerIssuedToken MaterializeWorkerTaskToken(
        Guid workerId,
        Guid sessionId,
        Guid taskId,
        int generation,
        string restoreEpoch,
        string kid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        if (!CanReplayKid(WorkerPortalSchemes.WorkerTask, kid))
        {
            throw new SecurityTokenException($"Signing key '{kid}' is no longer eligible for WorkerTask replay.");
        }

        var scheme = options.Value.WorkerTask;
        var claims = BuildBaseClaims(sessionId, taskId, generation, WorkerPortalSchemes.WorkerTask, restoreEpoch, jti, issuedAt);
        claims.Add(new Claim("workerId", workerId.ToString()));

        var token = WriteSignedToken(WorkerPortalSchemes.WorkerTask, scheme, kid, claims, issuedAt, expiresAt);
        return new WorkerIssuedToken(token, expiresAt, kid, jti);
    }

    public bool CanReplayKid(string scheme, string kid)
    {
        if (string.IsNullOrWhiteSpace(kid))
        {
            return false;
        }

        var current = options.Value;
        if (current.EmergencyRejectedKids.Contains(kid, StringComparer.Ordinal))
        {
            return false;
        }

        var schemeOptions = ResolveScheme(current, scheme);
        if (schemeOptions is null)
        {
            return false;
        }

        var entry = schemeOptions.Keys.FirstOrDefault(k => string.Equals(k.Kid, kid, StringComparison.Ordinal));
        if (entry is null)
        {
            return false;
        }

        if (entry.RetireAtUtc.HasValue && timeProvider.GetUtcNow() >= entry.RetireAtUtc.Value)
        {
            return false;
        }

        return TryCreateSigningKey(entry, out _);
    }

    public WorkerTokenValidationResult ValidateToken(string token, string expectedScheme)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return WorkerTokenValidationResult.Invalid;
        }

        var current = options.Value;
        var schemeOptions = ResolveScheme(current, expectedScheme);
        if (schemeOptions is null)
        {
            return WorkerTokenValidationResult.Invalid;
        }

        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = current.Issuer,
            ValidateAudience = true,
            ValidAudience = schemeOptions.Audience,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                if (!expires.HasValue)
                {
                    return false;
                }

                var now = timeProvider.GetUtcNow().UtcDateTime;
                return now < expires.Value && (!notBefore.HasValue || notBefore.Value <= now);
            },
            IssuerSigningKeyResolver = (_, _, kid, _) => ResolveSigningKeys(current, schemeOptions, kid),
        };

        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(token, validationParameters, out var validatedToken);

            if (validatedToken is not JwtSecurityToken jwt
                || !string.Equals(jwt.Header.Alg, SecurityAlgorithms.HmacSha256, StringComparison.Ordinal))
            {
                return WorkerTokenValidationResult.Invalid;
            }

            var purpose = principal.FindFirst("purpose")?.Value;
            if (!string.Equals(purpose, expectedScheme, StringComparison.Ordinal))
            {
                return WorkerTokenValidationResult.Invalid;
            }

            return new WorkerTokenValidationResult(true, principal);
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException or FormatException)
        {
            return WorkerTokenValidationResult.Invalid;
        }
    }

    private string WriteSignedToken(
        string schemeName,
        WorkerJwtSchemeOptions schemeOptions,
        string kid,
        List<Claim> claims,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        var current = options.Value;
        var keyEntry = schemeOptions.Keys.FirstOrDefault(k => string.Equals(k.Kid, kid, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"Signing key '{kid}' is not configured for scheme '{schemeName}'.");

        if (!TryCreateSigningKey(keyEntry, out var signingKey))
        {
            throw new InvalidOperationException($"Signing key '{kid}' for scheme '{schemeName}' is invalid.");
        }

        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: current.Issuer,
            audience: schemeOptions.Audience,
            claims: claims,
            notBefore: issuedAt.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        return handler.WriteToken(token);
    }

    private IEnumerable<SecurityKey> ResolveSigningKeys(
        WorkerJwtOptions current,
        WorkerJwtSchemeOptions schemeOptions,
        string? kid)
    {
        if (string.IsNullOrWhiteSpace(kid) || current.EmergencyRejectedKids.Contains(kid, StringComparer.Ordinal))
        {
            return [];
        }

        var entry = schemeOptions.Keys.FirstOrDefault(k => string.Equals(k.Kid, kid, StringComparison.Ordinal));
        if (entry is null)
        {
            return [];
        }

        if (entry.RetireAtUtc.HasValue && timeProvider.GetUtcNow() >= entry.RetireAtUtc.Value)
        {
            return [];
        }

        return TryCreateSigningKey(entry, out var signingKey) ? [signingKey] : [];
    }

    private static List<Claim> BuildBaseClaims(
        Guid sessionId,
        Guid taskId,
        int generation,
        string purpose,
        string restoreEpoch,
        Guid jti,
        DateTimeOffset issuedAt)
    {
        var sidString = sessionId.ToString();
        var iatSeconds = EpochTime.GetIntDate(issuedAt.UtcDateTime).ToString(CultureInfo.InvariantCulture);

        return
        [
            new Claim(JwtRegisteredClaimNames.Sub, sidString),
            new Claim("sid", sidString),
            new Claim("taskId", taskId.ToString()),
            new Claim("generation", generation.ToString(CultureInfo.InvariantCulture)),
            new Claim("purpose", purpose),
            new Claim("restoreEpoch", restoreEpoch),
            new Claim(JwtRegisteredClaimNames.Jti, jti.ToString()),
            new Claim(JwtRegisteredClaimNames.Iat, iatSeconds, ClaimValueTypes.Integer64),
        ];
    }

    private static DateTimeOffset ComputeExpiresAt(
        DateTimeOffset issuedAt,
        WorkerJwtSchemeOptions scheme,
        TimeSpan fallback)
    {
        if (scheme.LifetimeMinutes is { } minutes && minutes > 0)
        {
            return issuedAt.AddMinutes(minutes);
        }

        if (scheme.LifetimeHours is { } hours && hours > 0)
        {
            return issuedAt.AddHours(hours);
        }

        return issuedAt.Add(fallback);
    }

    private static WorkerJwtSchemeOptions? ResolveScheme(WorkerJwtOptions current, string scheme) => scheme switch
    {
        WorkerPortalSchemes.WorkerJoin => current.WorkerJoin,
        WorkerPortalSchemes.WorkerRecovery => current.WorkerRecovery,
        WorkerPortalSchemes.WorkerTask => current.WorkerTask,
        _ => null,
    };

    private static bool TryCreateSigningKey(WorkerSigningKeyOptions entry, out SymmetricSecurityKey signingKey)
    {
        signingKey = null!;
        if (string.IsNullOrWhiteSpace(entry.Key))
        {
            return false;
        }

        try
        {
            var bytes = Convert.FromBase64String(entry.Key);
            if (bytes.Length < 32)
            {
                return false;
            }

            signingKey = new SymmetricSecurityKey(bytes) { KeyId = entry.Kid };
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

internal sealed record WorkerTokenValidationResult(bool IsValid, ClaimsPrincipal? Principal)
{
    public static readonly WorkerTokenValidationResult Invalid = new(false, null);
}
