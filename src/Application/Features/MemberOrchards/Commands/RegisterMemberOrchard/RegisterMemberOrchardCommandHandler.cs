using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;

internal sealed class RegisterMemberOrchardCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<RegisterMemberOrchardCommand, Result<RegisterMemberOrchardResponseDto>>
{
    public async Task<Result<RegisterMemberOrchardResponseDto>> Handle(
        RegisterMemberOrchardCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = MemberOrchard.NormalizeCode(request.OrchardCode);

        var codeMatch = await orchardRepository.GetByCodeAsync(normalizedCode, cancellationToken);
        if (codeMatch is not null)
        {
            return Result.Failure<RegisterMemberOrchardResponseDto>(
                MemberOrchardErrors.CodeAlreadyExists(normalizedCode, codeMatch.OrchardName));
        }

        var owner = await userRepository.GetByIdAsync(request.TargetOwnerId, cancellationToken);
        if (owner is null || owner.IsDeleted || owner.Role != Roles.OrchardOwner)
        {
            return Result.Failure<RegisterMemberOrchardResponseDto>(UserErrors.NotFound(request.TargetOwnerId));
        }

        if (!owner.IsActive)
        {
            return Result.Failure<RegisterMemberOrchardResponseDto>(MemberOrchardErrors.OwnerInactive);
        }

        if (await orchardRepository.GetByOwnerIdAsync(owner.Id, cancellationToken) is not null)
        {
            return Result.Failure<RegisterMemberOrchardResponseDto>(MemberOrchardErrors.OwnerAlreadyAssigned);
        }

        var orchard = MemberOrchard.Create(
            normalizedCode,
            request.OrchardName,
            request.Address,
            request.ApproximateArea,
            request.ContactInformation,
            owner.Id);

        var response = new RegisterMemberOrchardResponseDto(
            orchard.Id,
            orchard.OrchardCode,
            orchard.OrchardName,
            orchard.Address,
            orchard.ApproximateArea,
            orchard.ContactInformation,
            orchard.Status);

        var history = ChangeHistory.Create(
            entityType: nameof(MemberOrchard),
            entityId: orchard.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new { Orchard = response, TargetOwnerId = owner.Id }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await orchardRepository.AddAsync(orchard, cancellationToken);
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(response);
    }
}
