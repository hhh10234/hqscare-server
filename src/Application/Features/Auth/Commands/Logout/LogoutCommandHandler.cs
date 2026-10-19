using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Auth.Commands.Logout;

internal sealed class LogoutCommandHandler(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    IJwtTokenGenerator jwtTokenGenerator,
    TimeProvider timeProvider,
    ITokenRevocationService tokenRevocationService)
    : IRequestHandler<LogoutCommand, Result>
{
    public async Task<Result> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow();
        await tokenRevocationService.RevokeSessionAsync(currentUser.Id, currentUser.SessionId, utcNow, cancellationToken);

        var tokenHash = jwtTokenGenerator.HashRefreshToken(request.RefreshToken);
        var user = await userRepository.GetByRefreshTokenHashAsync(tokenHash, cancellationToken);
        if (user is not null && user.Id == currentUser.Id)
        {
            var token = user.RefreshTokens.FirstOrDefault(t => t.TokenHash == tokenHash);
            token?.Revoke(utcNow);
        }

        return Result.Success();
    }
}
