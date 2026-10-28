using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Auth.Commands.RequestPasswordReset;

internal sealed class RequestPasswordResetCommandHandler(
    IUserRepository userRepository,
    IPasswordResetRepository passwordResetRepository,
    IPasswordResetCodeService passwordResetCodeService,
    TimeProvider timeProvider,
    ILogger<RequestPasswordResetCommandHandler> logger)
    : IRequestHandler<RequestPasswordResetCommand, Result>
{
    public async Task<Result> Handle(RequestPasswordResetCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = User.NormalizeEmail(request.Email);

        var cooldownAcquired = await passwordResetCodeService.TryAcquireCooldownAsync(normalizedEmail, cancellationToken);
        if (!cooldownAcquired)
        {
            return Result.Success();
        }

        var user = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            var syntheticUserId = Guid.NewGuid();
            _ = await passwordResetRepository.GetCoordinationByUserIdAsync(syntheticUserId, cancellationToken);
            var syntheticDelivery = PasswordResetDelivery.CreateSynthetic(timeProvider.GetUtcNow());
            await passwordResetRepository.AddDeliveryAsync(syntheticDelivery, cancellationToken);
            return Result.Success();
        }

        var coordination = await passwordResetRepository.GetCoordinationByUserIdAsync(user.Id, cancellationToken);
        int generation;
        if (coordination is null)
        {
            generation = 1;
            coordination = PasswordResetCoordination.Create(user.Id, initialGeneration: generation);
            await passwordResetRepository.AddCoordinationAsync(coordination, cancellationToken);
        }
        else
        {
            coordination.IncrementGeneration();
            generation = coordination.LatestCommittedGeneration;
        }

        var delivery = PasswordResetDelivery.Create(user.Id, generation, timeProvider.GetUtcNow());
        await passwordResetRepository.AddDeliveryAsync(delivery, cancellationToken);

        logger.LogInformation("Password reset delivery job created for coordination.");

        return Result.Success();
    }
}
