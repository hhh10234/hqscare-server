using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Users.Commands.DeleteUser;

internal sealed class DeleteUserCommandHandler(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    TimeProvider timeProvider,
    ITokenRevocationService tokenRevocationService,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    ILogger<DeleteUserCommandHandler> logger)
    : IRequestHandler<DeleteUserCommand, Result>
{
    public async Task<Result> Handle(DeleteUserCommand request, CancellationToken cancellationToken)
    {
        if (request.Id == currentUser.Id)
        {
            return Result.Failure(UserErrors.CannotDeleteSelf);
        }

        var user = await userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(request.Id));
        }

        var utcNow = timeProvider.GetUtcNow();
        user.SoftDelete(currentUser.Id, utcNow);
        await tokenRevocationService.RevokeAllAsync(user.Id, utcNow, cancellationToken);

        var actorId = currentUser.Id;
        var targetUserId = user.Id;
        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.UserDeleted(logger, actorId, targetUserId, clientIp));

        return Result.Success();
    }
}
