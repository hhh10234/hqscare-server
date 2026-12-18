using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Options;
using HQSCare.Application.Features.Auth.Contracts;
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
    IPasswordChangeGateService passwordChangeGateService,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator jwtTokenGenerator,
    TimeProvider timeProvider,
    ILoginAttemptService loginAttemptService,
    IDummyHashProvider dummyHashProvider,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    IOptions<TokenOptions> tokenOptions,
    ILogger<LoginCommandHandler> logger)
    : IRequestHandler<LoginCommand, Result<AuthResponse>>
{
    public async Task<Result<AuthResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var inputIdentifier = request.Identifier.Trim();
        var isEmail = inputIdentifier.Contains('@');

        User? user;
        if (isEmail)
        {
            var normalizedEmail = User.NormalizeEmail(inputIdentifier);
            user = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        }
        else
        {
            var normalizedUsername = User.NormalizeUsername(inputIdentifier);
            user = await userRepository.GetByUsernameAsync(normalizedUsername, cancellationToken);
        }

        var canonicalLockoutIdentifier = user != null
            ? user.Username
            : (isEmail ? User.NormalizeEmail(inputIdentifier) : User.NormalizeUsername(inputIdentifier));

        if (await loginAttemptService.IsLockedOutAsync(canonicalLockoutIdentifier, cancellationToken))
        {
            SecurityLogMessages.LoginRejectedLockedOut(logger, IdentifierMasker.Mask(canonicalLockoutIdentifier), clientIpProvider.ClientIp);
            return Result.Failure<AuthResponse>(UserErrors.AccountLockedTemporarily(loginAttemptService.LockoutMinutes));
        }

        var passwordCheckResult = user is not null
            ? passwordHasher.VerifyHashedPassword(user.PasswordHash, request.Password)
            : passwordHasher.VerifyHashedPassword(dummyHashProvider.DummyHash, request.Password);

        var isPasswordValid = (passwordCheckResult is PasswordCheckResult.Success or PasswordCheckResult.SuccessRehashNeeded)
            && user is not { HasTemporaryPassword: true, TemporaryPasswordConsumed: true };

        if (!isPasswordValid || user is null)
        {
            var failure = await loginAttemptService.RecordFailureAsync(canonicalLockoutIdentifier, cancellationToken);
            switch (failure.Outcome)
            {
                case LoginFailureOutcome.LockedNow:
                    SecurityLogMessages.LoginLockedOut(logger, IdentifierMasker.Mask(canonicalLockoutIdentifier), failure.LockoutEnd, clientIpProvider.ClientIp);
                    return Result.Failure<AuthResponse>(UserErrors.AccountLockedTemporarily(loginAttemptService.LockoutMinutes));
                case LoginFailureOutcome.AlreadyLocked:
                    SecurityLogMessages.LoginRejectedLockedOut(logger, IdentifierMasker.Mask(canonicalLockoutIdentifier), clientIpProvider.ClientIp);
                    return Result.Failure<AuthResponse>(UserErrors.AccountLockedTemporarily(loginAttemptService.LockoutMinutes));
                case LoginFailureOutcome.Counted:
                default:
                    SecurityLogMessages.LoginFailed(logger, IdentifierMasker.Mask(canonicalLockoutIdentifier), clientIpProvider.ClientIp);
                    return Result.Failure<AuthResponse>(UserErrors.InvalidCredentials);
            }
        }

        if (!user.IsActive)
        {
            SecurityLogMessages.LoginRejectedInactive(logger, user.Id, clientIpProvider.ClientIp);
            return Result.Failure<AuthResponse>(UserErrors.AccountLocked);
        }

        await loginAttemptService.ResetAsync(canonicalLockoutIdentifier, cancellationToken);

        if (passwordCheckResult == PasswordCheckResult.SuccessRehashNeeded)
        {
            var newPasswordHash = passwordHasher.HashPassword(request.Password);
            user.RehashPassword(newPasswordHash);
        }

        var utcNow = timeProvider.GetUtcNow();
        var sessionId = Guid.NewGuid();
        var loginResult = user.RegisterSuccessfulLogin(sessionId);
        if (loginResult.IsFailure)
        {
            return Result.Failure<AuthResponse>(loginResult.Error);
        }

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

        var mustChange = await passwordChangeGateService.MustChangePasswordAsync(user.Id, cancellationToken);
        mustChange |= user.MustChangePassword;

        return Result.Success(new AuthResponse(
            accessToken,
            rawRefreshToken,
            expiresAt,
            user.Role,
            MustChangePassword: mustChange));
    }
}
