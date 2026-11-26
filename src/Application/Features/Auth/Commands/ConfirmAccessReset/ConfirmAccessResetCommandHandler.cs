using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Auth.Commands.ConfirmAccessReset;

internal sealed class ConfirmAccessResetCommandHandler(
    IUserRepository userRepository,
    IAccessResetTokenService accessResetTokens,
    IPasswordHasher passwordHasher,
    ITokenRevocationService tokenRevocationService,
    IChangeHistoryRepository changeHistoryRepository,
    TimeProvider timeProvider)
    : IRequestHandler<ConfirmAccessResetCommand, Result>
{
    public async Task<Result> Handle(ConfirmAccessResetCommand request, CancellationToken cancellationToken)
    {
        // The token names its account; no target id is taken from the body (SPEC §4).
        if (!AccessResetToken.TryParse(request.Token, out var userId))
        {
            return Result.Failure(UserErrors.InvalidAccessResetToken);
        }

        var tokenHash = AccessResetToken.Hash(request.Token);
        var binding = await accessResetTokens.FindActiveBindingAsync(userId, tokenHash, cancellationToken);
        if (binding is null)
        {
            return Result.Failure(UserErrors.InvalidAccessResetToken);
        }

        var user = await userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null || !user.IsActive || user.IsDeleted || binding != AccessResetToken.Binding(user.PasswordHash))
        {
            return Result.Failure(UserErrors.InvalidAccessResetToken);
        }

        // Checked before consuming so a rejected password keeps the link usable.
        if (passwordHasher.VerifyHashedPassword(user.PasswordHash, request.NewPassword) != PasswordCheckResult.Failed)
        {
            return Result.Failure(ValidationError.FromItems([new ValidationErrorItem("newPassword",
                UserValidationCodes.NewPasswordSameAsCurrent, "New password must differ from the current password.")]));
        }

        if (!await accessResetTokens.TryConsumeAsync(userId, tokenHash, cancellationToken))
        {
            return Result.Failure(UserErrors.InvalidAccessResetToken);
        }

        var now = timeProvider.GetUtcNow();
        var wasRequired = user.MustChangePassword;
        user.ChangePassword(passwordHasher.HashPassword(request.NewPassword), now);
        await tokenRevocationService.RevokeAllAsync(user.Id, now, cancellationToken);
        user.AddDomainEvent(new UserPasswordChangedDomainEvent(user.Id, now));
        user.AddDomainEvent(new OrchardOwnerAccessResetDomainEvent(user.Id, user.Username, null, now));
        await changeHistoryRepository.AddAsync(ChangeHistory.Create(
            entityType: "User",
            entityId: user.Id,
            action: "Update",
            changedFields: "Password,MustChangePassword",
            oldValues: "{\"MustChangePassword\":" + (wasRequired ? "true" : "false") + "}",
            newValues: "{\"MustChangePassword\":false,\"Via\":\"AccessResetLink\"}",
            reason: "Password set through access reset link",
            changedBy: user.Id,
            actorType: ActorType.User,
            changedAt: now), cancellationToken);
        return Result.Success();
    }
}
