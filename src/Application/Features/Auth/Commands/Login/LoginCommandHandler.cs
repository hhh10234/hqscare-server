using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RefreshTokenEntity = HQSCare.Domain.Entities.RefreshToken;

namespace HQSCare.Application.Features.Auth.Commands.Login;

internal sealed class LoginCommandHandler(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator jwtTokenGenerator,
    TimeProvider timeProvider,
    ILoginAttemptService loginAttemptService,
    IDummyHashProvider dummyHashProvider,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    IOptions<TokenOptions> tokenOptions,
    ILogger<LoginCommandHandler> logger)
    : IRequestHandler<LoginCommand, Result<AuthResponseDto>>
{
    public async Task<Result<AuthResponseDto>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedUsername = User.NormalizeUsername(request.Username);

        if (await loginAttemptService.IsLockedOutAsync(normalizedUsername, cancellationToken))
        {
            SecurityLogMessages.LoginRejectedLockedOut(logger, IdentifierMasker.Mask(normalizedUsername), clientIpProvider.ClientIp);
            return Result.Failure<AuthResponseDto>(UserErrors.AccountLockedTemporarily(loginAttemptService.LockoutMinutes));
        }

        var user = await userRepository.GetByUsernameAsync(normalizedUsername, cancellationToken);
        var passwordCheckResult = user is not null
            ? passwordHasher.VerifyHashedPassword(user.PasswordHash, request.Password)
            : passwordHasher.VerifyHashedPassword(dummyHashProvider.DummyHash, request.Password);

        var isPasswordValid = passwordCheckResult is PasswordCheckResult.Success or PasswordCheckResult.SuccessRehashNeeded;

        if (!isPasswordValid || user is null)
        {
            var failure = await loginAttemptService.RecordFailureAsync(normalizedUsername, cancellationToken);
            switch (failure.Outcome)
            {
                case LoginFailureOutcome.LockedNow:
                    SecurityLogMessages.LoginLockedOut(logger, IdentifierMasker.Mask(normalizedUsername), failure.LockoutEnd, clientIpProvider.ClientIp);
                    return Result.Failure<AuthResponseDto>(UserErrors.AccountLockedTemporarily(loginAttemptService.LockoutMinutes));
                case LoginFailureOutcome.AlreadyLocked:
                    SecurityLogMessages.LoginRejectedLockedOut(logger, IdentifierMasker.Mask(normalizedUsername), clientIpProvider.ClientIp);
                    return Result.Failure<AuthResponseDto>(UserErrors.AccountLockedTemporarily(loginAttemptService.LockoutMinutes));
                case LoginFailureOutcome.Counted:
                default:
                    SecurityLogMessages.LoginFailed(logger, IdentifierMasker.Mask(normalizedUsername), clientIpProvider.ClientIp);
                    return Result.Failure<AuthResponseDto>(UserErrors.InvalidCredentials);
            }
        }

        if (!user.IsActive)
        {
            SecurityLogMessages.LoginRejectedInactive(logger, user.Id, clientIpProvider.ClientIp);
            return Result.Failure<AuthResponseDto>(UserErrors.AccountLocked);
        }

        await loginAttemptService.ResetAsync(normalizedUsername, cancellationToken);

        if (passwordCheckResult == PasswordCheckResult.SuccessRehashNeeded)
        {
            var newPasswordHash = passwordHasher.HashPassword(request.Password);
            user.RehashPassword(newPasswordHash);
        }

        var utcNow = timeProvider.GetUtcNow();
        var sessionId = Guid.NewGuid();
        var (accessToken, expiresAt) = jwtTokenGenerator.GenerateAccessToken(user, sessionId);
        var rawRefreshToken = jwtTokenGenerator.GenerateRefreshToken();
        var tokenHash = jwtTokenGenerator.HashRefreshToken(rawRefreshToken);

        user.RemoveExpiredRefreshTokens(utcNow);

        var refreshToken = RefreshTokenEntity.Create(
            user.Id,
            tokenHash,
            utcNow.AddDays(tokenOptions.Value.RefreshTokenDays),
            utcNow,
            sessionId: sessionId);

        user.AddRefreshToken(refreshToken);

        var userId = user.Id;
        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.LoginSucceeded(logger, userId, clientIp));

        return Result.Success(new AuthResponseDto(
            accessToken,
            rawRefreshToken,
            expiresAt,
            user.Role));
    }
}
