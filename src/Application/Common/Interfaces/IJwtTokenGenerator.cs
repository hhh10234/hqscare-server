using HQSCare.Domain.Entities;

namespace HQSCare.Application.Common.Interfaces;

public interface IJwtTokenGenerator
{
    (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user, Guid sessionId);

    string GenerateRefreshToken();

    string HashRefreshToken(string token);
}
