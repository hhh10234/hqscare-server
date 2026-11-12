using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Users.Commands.ToggleOrchardOwnerStatus;

internal sealed class ToggleOrchardOwnerStatusCommandHandler(
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ITokenRevocationService tokenRevocationService,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    ILogger<ToggleOrchardOwnerStatusCommandHandler> logger)
    : IRequestHandler<ToggleOrchardOwnerStatusCommand, Result>
{
    public async Task<Result> Handle(ToggleOrchardOwnerStatusCommand request, CancellationToken cancellationToken)
    {
        var targetUserId = request.TargetUserId;
        var user = await userRepository.GetByIdAsync(targetUserId, request.RowVersion, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(targetUserId));
        }

        if (user.Role != Roles.OrchardOwner)
        {
            return Result.Failure(UserErrors.CannotModifyNonOrchardOwner);
        }

        // Stale-before-noop check
        if (request.RowVersion is null || !user.RowVersion.SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var isActive = request.IsActive!.Value;
        if (user.IsActive == isActive)
        {
            return Result.Failure(UserErrors.StatusAlreadySet);
        }

        var utcNow = timeProvider.GetUtcNow();
        var oldStatus = user.IsActive ? "Active" : "Inactive";

        if (isActive)
        {
            user.Activate();
        }
        else
        {
            user.Deactivate(utcNow);
            await tokenRevocationService.RevokeAllAsync(user.Id, utcNow, cancellationToken);
        }

        var trimmedReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var changeHistory = ChangeHistory.Create(
            entityType: "User",
            entityId: user.Id,
            action: "StatusChange",
            changedFields: "IsActive",
            oldValues: JsonSerializer.Serialize(new { IsActive = oldStatus }),
            newValues: JsonSerializer.Serialize(new { IsActive = isActive ? "Active" : "Inactive" }),
            reason: trimmedReason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: utcNow);

        await changeHistoryRepository.AddAsync(changeHistory, cancellationToken);

        var actorId = currentUser.Id;
        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.UserStatusChanged(logger, actorId, targetUserId, isActive, clientIp));

        return Result.Success();
    }
}
