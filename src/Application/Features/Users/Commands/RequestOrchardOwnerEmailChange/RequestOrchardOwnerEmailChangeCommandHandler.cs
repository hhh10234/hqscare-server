using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Users.Commands.RequestOrchardOwnerEmailChange;

internal sealed class RequestOrchardOwnerEmailChangeCommandHandler(
    IUserRepository users,
    IRecoveryEmailChangeService emailChanges,
    IChangeHistoryRepository history,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<RequestOrchardOwnerEmailChangeCommand, Result>
{
    public async Task<Result> Handle(RequestOrchardOwnerEmailChangeCommand request, CancellationToken cancellationToken)
    {
        var owner = await users.GetByIdAsync(request.TargetUserId, request.RowVersion, cancellationToken);
        if (owner is null)
        {
            return Result.Failure(UserErrors.NotFound(request.TargetUserId));
        }

        if (owner.Role != Roles.OrchardOwner)
        {
            return Result.Failure(UserErrors.CannotModifyNonOrchardOwner);
        }

        if (!owner.RowVersion.SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (!owner.IsActive)
        {
            return Result.Failure(UserErrors.AccountInactive);
        }

        if (owner.Email == request.Email)
        {
            return Result.Failure(UserErrors.EmailUnchanged);
        }

        if (await users.ExistsByEmailAsync(request.Email, owner.Id, cancellationToken))
        {
            return Result.Failure(UserErrors.EmailAlreadyExists);
        }

        // The code goes to the new mailbox and binds to the owner; the email changes only when the owner confirms it.
        if (!await emailChanges.TrySendCodeAsync(owner.Id, request.Email, request.RowVersion, currentUser.Id, cancellationToken))
        {
            return Result.Failure(UserErrors.EmailChangeCooldown);
        }

        // The audit action set is fixed by a database check constraint; the pending email marks this as an intent, not a change.
        await history.AddAsync(ChangeHistory.Create(
            entityType: "User", entityId: owner.Id, action: "Update", changedFields: "PendingEmail",
            oldValues: JsonSerializer.Serialize(new { owner.Email, PendingEmail = (string?)null }),
            newValues: JsonSerializer.Serialize(new { owner.Email, PendingEmail = request.Email }),
            reason: request.Reason,
            changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow()), cancellationToken);
        return Result.Success();
    }
}
