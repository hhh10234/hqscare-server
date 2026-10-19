using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HQSCare.Infrastructure.Authentication;

internal sealed class JwtTokenGenerator(
    IOptions<JwtOptions> jwtOptions,
    IOptions<TokenOptions> tokenOptions,
    TimeProvider timeProvider)
    : IJwtTokenGenerator
{
    private readonly byte[] _keyBytes = JwtKeyHelper.TryDecodeKey(jwtOptions.Value.Key, out var bytes) == JwtKeyDecodeStatus.Success
        ? bytes
        : throw new InvalidOperationException("Invalid JWT signing key configuration.");

    public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user, Guid sessionId)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("SessionId cannot be empty.", nameof(sessionId));
        }

        var options = jwtOptions.Value;

        var utcNow = timeProvider.GetUtcNow();
        var expiresAt = utcNow.AddMinutes(tokenOptions.Value.AccessTokenMinutes);
        var iatMs = utcNow.ToUnixTimeMilliseconds();

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(CustomClaimTypes.SessionId, sessionId.ToString()),
            new(CustomClaimTypes.IssuedAtMilliseconds, iatMs.ToString(CultureInfo.InvariantCulture)),
        };

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            IssuedAt = utcNow.UtcDateTime,
            NotBefore = utcNow.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Issuer = options.Issuer,
            Audience = options.Audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(_keyBytes),
                SecurityAlgorithms.HmacSha256),
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.CreateToken(tokenDescriptor);
        var tokenString = tokenHandler.WriteToken(token);

        return (tokenString, expiresAt);
    }

    public string GenerateRefreshToken()
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(randomBytes);
    }

    public string HashRefreshToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes);
    }
}
