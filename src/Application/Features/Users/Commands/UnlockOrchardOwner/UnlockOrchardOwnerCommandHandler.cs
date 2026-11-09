using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Users.Commands.UnlockOrchardOwner;

internal sealed class UnlockOrchardOwnerCommandHandler(
    IUserRepository userRepository,
    ILoginAttemptService loginAttemptService,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<UnlockOrchardOwnerCommand, Result>
{
    public async Task<Result> Handle(UnlockOrchardOwnerCommand request, CancellationToken cancellationToken)
    {
        var targetUserId = request.TargetUserId;
        var user = await userRepository.GetByIdAsync(targetUserId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(targetUserId));
        }

        if (user.Role != Roles.OrchardOwner)
        {
            return Result.Failure(UserErrors.CannotModifyNonOrchardOwner);
        }

        if (!user.IsActive)
        {
            return Result.Failure(UserErrors.AccountInactive);
        }

        var unlocked = await loginAttemptService.TryUnlockAsync(user.Username, cancellationToken);
        if (!unlocked)
        {
            return Result.Failure(UserErrors.AccountNotLocked);
        }

        var now = timeProvider.GetUtcNow();
        var changeHistory = ChangeHistory.Create(
            entityType: "User",
            entityId: user.Id,
            action: "StatusChange",
            changedFields: "LockoutStatus",
            oldValues: "{\"LockoutStatus\":\"Locked\"}",
            newValues: "{\"LockoutStatus\":\"Unlocked\"}",
            reason: request.Reason.Trim(),
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now);

        await changeHistoryRepository.AddAsync(changeHistory, cancellationToken);

        return Result.Success();
    }
}
