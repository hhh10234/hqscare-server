using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;

internal sealed class CreateOrchardOwnerCommandHandler(
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IPasswordChangeGateService passwordChangeGateService,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    ILogger<CreateOrchardOwnerCommandHandler> logger)
    : IRequestHandler<CreateOrchardOwnerCommand, Result<CreateOrchardOwnerResponse>>
{
    public async Task<Result<CreateOrchardOwnerResponse>> Handle(
        CreateOrchardOwnerCommand request,
        CancellationToken cancellationToken)
    {
        if (await userRepository.ExistsByUsernameAsync(request.Username, cancellationToken))
        {
            return Result.Failure<CreateOrchardOwnerResponse>(UserErrors.UsernameAlreadyExists);
        }

        if (await userRepository.ExistsByEmailAsync(request.Email, cancellationToken))
        {
            return Result.Failure<CreateOrchardOwnerResponse>(UserErrors.EmailAlreadyExists);
        }

        if (await userRepository.ExistsByPhoneNumberAsync(request.PhoneNumber, null, cancellationToken))
        {
            return Result.Failure<CreateOrchardOwnerResponse>(UserErrors.PhoneNumberAlreadyExists);
        }

        var passwordHash = passwordHasher.HashPassword(request.InitialPassword);
        var user = User.Create(
            request.Username,
            request.Email,
            passwordHash,
            request.FullName,
            request.PhoneNumber,
            Roles.OrchardOwner);

        user.RequirePasswordChange();
        await userRepository.AddAsync(user, cancellationToken);
        await passwordChangeGateService.SetMustChangePasswordAsync(user.Id, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var newValues = JsonSerializer.Serialize(new
        {
            user.Username,
            user.Email,
            user.FullName,
            user.PhoneNumber,
            user.Role
        });

        var changeHistory = ChangeHistory.Create(
            entityType: "User",
            entityId: user.Id,
            action: "Create",
            changedFields: "Username,Email,FullName,PhoneNumber,Role",
            oldValues: null,
            newValues: newValues,
            reason: "Initial orchard owner account creation",
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now);

        await changeHistoryRepository.AddAsync(changeHistory, cancellationToken);

        var userId = user.Id;
        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.UserRegistered(logger, userId, clientIp));

        return Result.Success(new CreateOrchardOwnerResponse(
            user.Id,
            user.Username,
            user.Email,
            user.FullName,
            user.PhoneNumber,
            user.Role,
            null));
    }
}
