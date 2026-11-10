using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RefreshTokenEntity = HQSCare.Domain.Entities.RefreshToken;

namespace HQSCare.Application.Features.Auth.Commands.RefreshToken;

internal sealed class RefreshTokenCommandHandler(
    IUserRepository userRepository,
    IJwtTokenGenerator jwtTokenGenerator,
    TimeProvider timeProvider,
    ITokenRevocationService tokenRevocationService,
    IPasswordChangeGateService passwordChangeGateService,
    IClientIpProvider clientIpProvider,
    IOptions<TokenOptions> tokenOptions,
    ILogger<RefreshTokenCommandHandler> logger)
    : IRequestHandler<RefreshTokenCommand, Result<AuthResponseDto>>
{
    public async Task<Result<AuthResponseDto>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var tokenHash = jwtTokenGenerator.HashRefreshToken(request.RefreshToken);
        var user = await userRepository.GetByRefreshTokenHashAsync(tokenHash, cancellationToken);
        if (user is null)
        {
            return Result.Failure<AuthResponseDto>(AuthErrors.InvalidRefreshToken);
        }

        var currentToken = user.RefreshTokens.FirstOrDefault(t => t.TokenHash == tokenHash);
        if (currentToken is null)
        {
            return Result.Failure<AuthResponseDto>(AuthErrors.InvalidRefreshToken);
        }

        var utcNow = timeProvider.GetUtcNow();

        if (await tokenRevocationService.IsRevokedAsync(user.Id, currentToken.CreatedAt, cancellationToken))
        {
            return Result.Failure<AuthResponseDto>(AuthErrors.InvalidRefreshToken);
        }

        // Reuse detection: if token is already revoked, this indicates possible token theft!
        if (currentToken.IsRevoked)
        {
            SecurityLogMessages.RefreshTokenReused(logger, user.Id, clientIpProvider.ClientIp);
            await tokenRevocationService.RevokeAllAsync(user.Id, utcNow, cancellationToken);
            return Result.Failure<AuthResponseDto>(AuthErrors.RefreshTokenReused);
        }

        if (await tokenRevocationService.IsSessionRevokedAsync(user.Id, currentToken.SessionId, cancellationToken))
        {
            return Result.Failure<AuthResponseDto>(AuthErrors.InvalidRefreshToken);
        }

        if (currentToken.IsExpired(utcNow))
        {
            return Result.Failure<AuthResponseDto>(AuthErrors.InvalidRefreshToken);
        }

        if (!user.IsActive)
        {
            return Result.Failure<AuthResponseDto>(UserErrors.AccountLocked);
        }

        // Token rotation
        var newRawRefreshToken = jwtTokenGenerator.GenerateRefreshToken();
        var newTokenHash = jwtTokenGenerator.HashRefreshToken(newRawRefreshToken);

        currentToken.Revoke(utcNow, replacedByTokenHash: newTokenHash);

        user.RemoveExpiredRefreshTokens(utcNow);

        var sessionId = currentToken.SessionId;

        var newRefreshToken = RefreshTokenEntity.Create(
            user.Id,
            newTokenHash,
            utcNow.AddDays(tokenOptions.Value.RefreshTokenDays),
            utcNow,
            sessionId: sessionId);

        user.AddRefreshToken(newRefreshToken);

        var (accessToken, expiresAt) = jwtTokenGenerator.GenerateAccessToken(user, sessionId);
        var mustChange = await passwordChangeGateService.MustChangePasswordAsync(user.Id, cancellationToken);

        return Result.Success(new AuthResponseDto(
            accessToken,
            newRawRefreshToken,
            expiresAt,
            user.Role,
            MustChangePassword: mustChange));
    }
}
