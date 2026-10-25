using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;

internal sealed class CreateOrchardOwnerCommandHandler(
    IUserRepository userRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IPasswordHasher passwordHasher,
    IClientIpProvider clientIpProvider,
    ISecurityLogCollector securityLogCollector,
    ILogger<CreateOrchardOwnerCommandHandler> logger)
    : IRequestHandler<CreateOrchardOwnerCommand, Result<CreateOrchardOwnerResponseDto>>
{
    public async Task<Result<CreateOrchardOwnerResponseDto>> Handle(
        CreateOrchardOwnerCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedUsername = User.NormalizeUsername(request.Username);
        if (await userRepository.ExistsByUsernameAsync(normalizedUsername, cancellationToken))
        {
            return Result.Failure<CreateOrchardOwnerResponseDto>(UserErrors.UsernameAlreadyExists);
        }

        var normalizedEmail = User.NormalizeEmail(request.Email);
        if (await userRepository.ExistsByEmailAsync(normalizedEmail, cancellationToken))
        {
            return Result.Failure<CreateOrchardOwnerResponseDto>(UserErrors.EmailAlreadyExists);
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null)
        {
            return Result.Failure<CreateOrchardOwnerResponseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var passwordHash = passwordHasher.HashPassword(request.InitialPassword);
        var user = User.Create(
            normalizedUsername,
            normalizedEmail,
            passwordHash,
            request.FullName,
            request.PhoneNumber,
            Roles.OrchardOwner);

        var assignResult = orchard.AssignOwner(user.Id);
        if (assignResult.IsFailure)
        {
            return Result.Failure<CreateOrchardOwnerResponseDto>(assignResult.Error);
        }

        await userRepository.AddAsync(user, cancellationToken);

        var userId = user.Id;
        var clientIp = clientIpProvider.ClientIp;
        securityLogCollector.Enqueue(() => SecurityLogMessages.UserRegistered(logger, userId, clientIp));

        return Result.Success(new CreateOrchardOwnerResponseDto(
            user.Id,
            user.Username,
            user.Email,
            user.FullName,
            user.PhoneNumber,
            user.Role,
            orchard.Id));
    }
}
