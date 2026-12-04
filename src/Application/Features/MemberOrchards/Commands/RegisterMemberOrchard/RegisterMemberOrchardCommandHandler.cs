using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Models;
#endif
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
#if !NAME_KEY_DROP
    IMemberOrchardLegacyCodes legacyCodes,
#endif
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
#if NAME_KEY_DROP
    TimeProvider timeProvider)
#else
    TimeProvider timeProvider,
    Func<Guid>? candidateGuidProvider = null)
#endif
    : IRequestHandler<RegisterMemberOrchardCommand, Result<RegisterMemberOrchardResponseDto>>
{
#if !NAME_KEY_DROP
    private const int MaxCodeAllocationAttempts = 5;
#endif

    public async Task<Result<RegisterMemberOrchardResponseDto>> Handle(
        RegisterMemberOrchardCommand request,
        CancellationToken cancellationToken)
    {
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

#if !NAME_KEY_DROP
        var normalizedCode = await AllocateCodeAsync(cancellationToken);
        if (normalizedCode is null)
        {
            return Result.Failure<RegisterMemberOrchardResponseDto>(CommonErrors.UniqueConstraintViolation);
        }
#endif

        var orchard = MemberOrchard.Create(
            request.OrchardName,
            request.Address,
            request.ApproximateArea,
            request.ContactInformation,
            owner.Id);

        var response = new RegisterMemberOrchardResponseDto(
            orchard.Id,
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
            newValues: JsonSerializer.Serialize(new
            {
                Orchard = new
                {
                    orchard.Id,
#if !NAME_KEY_DROP
                    OrchardCode = normalizedCode,
#endif
                    orchard.OrchardName,
                    orchard.Address,
                    orchard.ApproximateArea,
                    orchard.ContactInformation,
                    orchard.Status
                },
                TargetOwnerId = owner.Id
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

#if NAME_KEY_DROP
        await orchardRepository.AddAsync(orchard, cancellationToken);
#else
        await legacyCodes.AddAsync(orchard, normalizedCode, codeWasSupplied: false, cancellationToken);
#endif
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(response);
    }

#if !NAME_KEY_DROP
    private async Task<string?> AllocateCodeAsync(CancellationToken cancellationToken)
    {
        var nextGuid = candidateGuidProvider ?? Guid.NewGuid;
        for (var attempt = 0; attempt < MaxCodeAllocationAttempts; attempt++)
        {
            var candidate = LegacyCatalogCode.Normalize($"BRIDGED_{nextGuid():N}");
            if (await legacyCodes.FindNameByCodeAsync(candidate, cancellationToken) is null)
            {
                return candidate;
            }
        }

        return null;
    }
#endif
}
