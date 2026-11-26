using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Account.Commands.RequestEmailVerification;

internal sealed class RequestEmailVerificationCommandHandler(
    IUserRepository users,
    ICurrentUser currentUser,
    IEmailVerificationService verifications) : IRequestHandler<RequestEmailVerificationCommand, Result>
{
    public async Task<Result> Handle(RequestEmailVerificationCommand request, CancellationToken cancellationToken)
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

        // The code goes to the stored email; the client cannot choose the mailbox being proven.
        return await verifications.TrySendCodeAsync(user.Id, user.Email, request.RowVersion, cancellationToken)
            ? Result.Success()
            : Result.Failure(UserErrors.EmailVerificationCooldown);
    }
}
