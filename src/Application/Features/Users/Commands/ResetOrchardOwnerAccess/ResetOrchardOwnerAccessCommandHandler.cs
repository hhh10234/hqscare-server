using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;

internal sealed class ResetOrchardOwnerAccessCommandHandler(
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ITokenRevocationService tokenRevocationService,
    IAccessResetTokenService accessResetTokens,
    IAccessResetMail accessResetMail,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ResetOrchardOwnerAccessCommand, Result>
{
    public async Task<Result> Handle(ResetOrchardOwnerAccessCommand request, CancellationToken cancellationToken)
    {
        var user = await userRepository.GetByIdAsync(request.TargetUserId, request.RowVersion, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(request.TargetUserId));
        }

        if (user.Role != Roles.OrchardOwner)
        {
            return Result.Failure(UserErrors.CannotModifyNonOrchardOwner);
        }

        if (!user.RowVersion.SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (!user.IsActive)
        {
            return Result.Failure(UserErrors.AccountInactive);
        }

        if (user.EmailVerifiedAt is null)
        {
            return Result.Failure(UserErrors.ContactEmailNotVerified);
        }

        // The link goes only to the verified mailbox; the representative never sees a token, link or credential.
        var token = AccessResetToken.Create(user.Id);
        var tokenHash = AccessResetToken.Hash(token);
        await accessResetTokens.IssueAsync(user.Id, tokenHash, AccessResetToken.Binding(user.PasswordHash), cancellationToken);
        if (!await accessResetMail.TrySendLinkAsync(user.Email, token, cancellationToken))
        {
            await accessResetTokens.DiscardAsync(user.Id, tokenHash, cancellationToken);
            return Result.Failure(UserErrors.AccessResetDeliveryFailed);
        }

        var now = timeProvider.GetUtcNow();
        user.RequirePasswordChange();
        user.RevokeAllRefreshTokens(now);
        await tokenRevocationService.RevokeAllAsync(user.Id, now, cancellationToken);
        // The link becomes usable only after this reset commits (activation runs in the post-commit event handler).
        user.AddDomainEvent(new OrchardOwnerAccessResetDomainEvent(user.Id, user.Username, tokenHash, now));

        await changeHistoryRepository.AddAsync(ChangeHistory.Create(
            entityType: "User",
            entityId: user.Id,
            action: "Update",
            changedFields: "MustChangePassword,Sessions",
            oldValues: "{\"MustChangePassword\":false}",
            newValues: "{\"MustChangePassword\":true,\"IdentityVerified\":true,\"ResetLinkSent\":true}",
            reason: request.Reason.Trim(),
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now), cancellationToken);

        return Result.Success();
    }
}
