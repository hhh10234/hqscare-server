using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Account.Commands.ConfirmEmailVerification;

internal sealed class ConfirmEmailVerificationCommandHandler(
    IUserRepository users,
    ICurrentUser currentUser,
    IEmailVerificationService verifications,
    IChangeHistoryRepository history,
    TimeProvider clock) : IRequestHandler<ConfirmEmailVerificationCommand, Result>
{
    public async Task<Result> Handle(ConfirmEmailVerificationCommand request, CancellationToken cancellationToken)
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

        if (user.EmailVerifiedAt is not null)
        {
            return Result.Failure(UserErrors.EmailAlreadyVerified);
        }

        if (!await verifications.VerifyAndConsumeAsync(user.Id, user.Email, request.RowVersion, request.Code, cancellationToken))
        {
            return Result.Failure(UserErrors.InvalidEmailVerificationCode);
        }

        var verifiedAt = clock.GetUtcNow();
        user.MarkEmailVerified(verifiedAt);
        await history.AddAsync(ChangeHistory.Create(
            entityType: "User", entityId: user.Id, action: "Update", changedFields: "EmailVerifiedAt",
            oldValues: JsonSerializer.Serialize(new { EmailVerifiedAt = (DateTimeOffset?)null }),
            newValues: JsonSerializer.Serialize(new { EmailVerifiedAt = verifiedAt }),
            reason: "Current email verified by mailbox code",
            changedBy: currentUser.Id, actorType: ActorType.User, changedAt: verifiedAt), cancellationToken);
        return Result.Success();
    }
}
