using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Logging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Account.Commands.ChangePassword;

internal sealed class ChangePasswordCommandHandler(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IChangeHistoryRepository changeHistoryRepository,
    TimeProvider timeProvider,
    ITokenRevocationService tokenRevocationService,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    ILogger<ChangePasswordCommandHandler> logger)
    : IRequestHandler<ChangePasswordCommand, Result>
{
    public async Task<Result> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;
        var user = await userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(userId));
        }

        var checkResult = passwordHasher.VerifyHashedPassword(user.PasswordHash, request.CurrentPassword);
        if (checkResult == PasswordCheckResult.Failed)
        {
            SecurityLogMessages.PasswordChangeRejected(logger, userId, clientIpProvider.ClientIp);
            return Result.Failure(UserErrors.InvalidCurrentPassword);
        }

        var utcNow = timeProvider.GetUtcNow();
        var newPasswordHash = passwordHasher.HashPassword(request.NewPassword);
        user.ChangePassword(newPasswordHash, utcNow);
        user.AddDomainEvent(new UserPasswordChangedDomainEvent(userId, utcNow));
        await tokenRevocationService.RevokeAllAsync(userId, utcNow, cancellationToken);

        var changeHistory = ChangeHistory.Create(
            entityType: "User",
            entityId: userId,
            action: "Update",
            changedFields: "Password",
            oldValues: null,
            newValues: null,
            reason: "User password changed",
            changedBy: userId,
            actorType: ActorType.User,
            changedAt: utcNow);

        await changeHistoryRepository.AddAsync(changeHistory, cancellationToken);

        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.PasswordChanged(logger, userId, clientIp));

        return Result.Success();
    }
}
