using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Users.Commands.UpdateUserStatus;

internal sealed class UpdateUserStatusCommandHandler(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    TimeProvider timeProvider,
    ITokenRevocationService tokenRevocationService,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    ILogger<UpdateUserStatusCommandHandler> logger)
    : IRequestHandler<UpdateUserStatusCommand, Result>
{
    public async Task<Result> Handle(UpdateUserStatusCommand request, CancellationToken cancellationToken)
    {
        var isActive = request.IsActive ?? throw new InvalidOperationException("Active status is required.");

        if (request.Id == currentUser.Id && !isActive)
        {
            return Result.Failure(UserErrors.CannotDeactivateSelf);
        }

        var user = await userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(request.Id));
        }

        if (isActive)
        {
            user.Activate();
        }
        else
        {
            var utcNow = timeProvider.GetUtcNow();
            user.Deactivate(utcNow);
            await tokenRevocationService.RevokeAllAsync(user.Id, utcNow, cancellationToken);
        }

        var actorId = currentUser.Id;
        var targetUserId = user.Id;
        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.UserStatusChanged(logger, actorId, targetUserId, isActive, clientIp));

        return Result.Success();
    }
}
