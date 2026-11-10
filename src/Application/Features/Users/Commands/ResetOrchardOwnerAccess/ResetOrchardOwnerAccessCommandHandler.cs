using System.Security.Cryptography;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;

internal sealed class ResetOrchardOwnerAccessCommandHandler(
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IPasswordHasher passwordHasher,
    ITokenRevocationService tokenRevocationService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    ILogger<ResetOrchardOwnerAccessCommandHandler> logger)
    : IRequestHandler<ResetOrchardOwnerAccessCommand, Result<ResetOrchardOwnerAccessResponseDto>>
{
    public async Task<Result<ResetOrchardOwnerAccessResponseDto>> Handle(
        ResetOrchardOwnerAccessCommand request, CancellationToken cancellationToken)
    {
        var user = await userRepository.GetByIdAsync(request.TargetUserId, request.RowVersion, cancellationToken);
        if (user is null)
        {
            return Result.Failure<ResetOrchardOwnerAccessResponseDto>(UserErrors.NotFound(request.TargetUserId));
        }

        if (user.Role != Roles.OrchardOwner)
        {
            return Result.Failure<ResetOrchardOwnerAccessResponseDto>(UserErrors.CannotModifyNonOrchardOwner);
        }

        if (!user.RowVersion.SequenceEqual(request.RowVersion))
        {
            return Result.Failure<ResetOrchardOwnerAccessResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (!user.IsActive)
        {
            return Result.Failure<ResetOrchardOwnerAccessResponseDto>(UserErrors.AccountInactive);
        }

        var temporaryPassword = "Aa1!" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var now = timeProvider.GetUtcNow();
        user.SetTemporaryPassword(passwordHasher.HashPassword(temporaryPassword), now);
        await tokenRevocationService.RevokeAllAsync(user.Id, now, cancellationToken);
        user.AddDomainEvent(new OrchardOwnerAccessResetDomainEvent(user.Username, now));

        await changeHistoryRepository.AddAsync(ChangeHistory.Create(
            entityType: "User",
            entityId: user.Id,
            action: "Update",
            changedFields: "Password,MustChangePassword,LockoutStatus",
            oldValues: null,
            newValues: "{\"MustChangePassword\":true,\"IdentityVerified\":true}",
            reason: request.Reason.Trim(),
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now), cancellationToken);

        var userId = user.Id;
        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.PasswordChanged(logger, userId, clientIp));
        return Result.Success(new ResetOrchardOwnerAccessResponseDto(temporaryPassword));
    }
}
