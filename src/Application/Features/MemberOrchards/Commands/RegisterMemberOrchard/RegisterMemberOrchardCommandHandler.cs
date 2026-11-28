using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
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
    IMemberOrchardLegacyCodes legacyCodes,
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    Func<Guid>? candidateGuidProvider = null)
    : IRequestHandler<RegisterMemberOrchardCommand, Result<RegisterMemberOrchardResponseDto>>
{
    private const int MaxCodeAllocationAttempts = 5;

    public async Task<Result<RegisterMemberOrchardResponseDto>> Handle(
        RegisterMemberOrchardCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = request.OrchardCode is { } providedCode
            ? LegacyCatalogCode.Normalize(providedCode)
            : null;

        if (normalizedCode is not null)
        {
            var codeMatch = await legacyCodes.FindNameByCodeAsync(normalizedCode, cancellationToken);
            if (codeMatch is not null)
            {
                return Result.Failure<RegisterMemberOrchardResponseDto>(
                    MemberOrchardErrors.CodeAlreadyExists(normalizedCode, codeMatch));
            }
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

        if (normalizedCode is null)
        {
            normalizedCode = await AllocateCodeAsync(cancellationToken);
            if (normalizedCode is null)
            {
                return Result.Failure<RegisterMemberOrchardResponseDto>(CommonErrors.UniqueConstraintViolation);
            }
        }

        var orchard = MemberOrchard.Create(
            request.OrchardName,
            request.Address,
            request.ApproximateArea,
            request.ContactInformation,
            owner.Id);

        var response = new RegisterMemberOrchardResponseDto(
            orchard.Id,
            normalizedCode,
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

        await legacyCodes.AddAsync(orchard, normalizedCode, cancellationToken);
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(response);
    }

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
}
