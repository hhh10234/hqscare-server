using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Account.Commands.ConfirmRecoveryEmailChange;

internal sealed class ConfirmRecoveryEmailChangeCommandHandler(
    IUserRepository users,
    ICurrentUser currentUser,
    IRecoveryEmailChangeService emailChanges,
    IChangeHistoryRepository history,
    TimeProvider clock) : IRequestHandler<ConfirmRecoveryEmailChangeCommand, Result>
{
    public async Task<Result> Handle(ConfirmRecoveryEmailChangeCommand request, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(currentUser.Id, request.RowVersion, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(currentUser.Id));
        }

        if (!user.RowVersion.SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (await users.ExistsByEmailAsync(request.Email, user.Id, cancellationToken))
        {
            return Result.Failure(UserErrors.EmailAlreadyExists);
        }

        var verification = await emailChanges.VerifyAndConsumeAsync(user.Id, request.Email, request.RowVersion, request.Code, cancellationToken);
        if (!verification.IsValid)
        {
            return Result.Failure(UserErrors.InvalidEmailChangeCode);
        }

        if (user.Email == request.Email)
        {
            return Result.Success();
        }

        var oldValues = JsonSerializer.Serialize(new { user.Email, user.EmailVerifiedAt });
        var verifiedAt = clock.GetUtcNow();
        user.ChangeEmailVerified(request.Email, verifiedAt);
        await history.AddAsync(ChangeHistory.Create(
            entityType: "User", entityId: user.Id, action: "Update", changedFields: "Email,EmailVerifiedAt",
            oldValues: oldValues,
            newValues: verification.InitiatedBy is { } initiatedBy
                ? JsonSerializer.Serialize(new { user.Email, user.EmailVerifiedAt, InitiatedBy = initiatedBy })
                : JsonSerializer.Serialize(new { user.Email, user.EmailVerifiedAt }),
            reason: verification.InitiatedBy is null
                ? "Recovery email changed after new mailbox verification"
                : "Email change initiated by a cooperative representative confirmed by the account holder",
            changedBy: currentUser.Id, actorType: ActorType.User, changedAt: verifiedAt), cancellationToken);
        return Result.Success();
    }
}
