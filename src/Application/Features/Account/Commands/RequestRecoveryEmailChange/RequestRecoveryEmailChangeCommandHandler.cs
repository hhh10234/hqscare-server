using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Account.Commands.RequestRecoveryEmailChange;

internal sealed class RequestRecoveryEmailChangeCommandHandler(
    IUserRepository users,
    ICurrentUser currentUser,
    IRecoveryEmailChangeService emailChanges) : IRequestHandler<RequestRecoveryEmailChangeCommand, Result>
{
    public async Task<Result> Handle(RequestRecoveryEmailChangeCommand request, CancellationToken cancellationToken)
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

        return await emailChanges.TrySendCodeAsync(user.Id, request.Email, request.RowVersion, initiatedBy: null, cancellationToken)
            ? Result.Success()
            : Result.Failure(UserErrors.EmailChangeCooldown);
    }
}
