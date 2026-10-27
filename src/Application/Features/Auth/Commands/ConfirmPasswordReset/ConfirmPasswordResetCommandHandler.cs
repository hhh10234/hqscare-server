using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Auth.Commands.ConfirmPasswordReset;

internal sealed class ConfirmPasswordResetCommandHandler(
    IUserRepository userRepository,
    IPasswordResetCodeService passwordResetCodeService,
    ITokenRevocationService tokenRevocationService,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider,
    ILogger<ConfirmPasswordResetCommandHandler> logger)
    : IRequestHandler<ConfirmPasswordResetCommand, Result>
{
    public async Task<Result> Handle(ConfirmPasswordResetCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = User.NormalizeEmail(request.Email);
        var user = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            return Result.Failure(AuthErrors.InvalidPasswordResetCode);
        }

        var codeHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request.Code.Trim())));
        var verifyResult = await passwordResetCodeService.VerifyAndConsumeCodeAsync(normalizedEmail, codeHash, cancellationToken);

        if (verifyResult != PasswordResetVerifyResult.Success)
        {
            return Result.Failure(AuthErrors.InvalidPasswordResetCode);
        }

        var now = timeProvider.GetUtcNow();

        await tokenRevocationService.RevokeAllAsync(user.Id, now, cancellationToken);

        var newPasswordHash = passwordHasher.HashPassword(request.NewPassword);
        user.ChangePassword(newPasswordHash, now);

        logger.LogInformation("Password reset successfully confirmed and sessions revoked.");

        return Result.Success();
    }
}
