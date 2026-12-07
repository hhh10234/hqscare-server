using System.Text.Json;
using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;

public sealed record AcknowledgeProtocolAdoptionCommand(
    Guid VarietyLifecycleId,
    Guid? MemberOrchardId = null) : ICommand<Result<ProtocolAdoptionDto>>;

public sealed class AcknowledgeProtocolAdoptionCommandValidator : AbstractValidator<AcknowledgeProtocolAdoptionCommand>
{
    public AcknowledgeProtocolAdoptionCommandValidator()
    {
        RuleFor(x => x.VarietyLifecycleId)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        When(x => x.MemberOrchardId.HasValue, () =>
        {
            RuleFor(x => x.MemberOrchardId!.Value)
                .NotEqual(Guid.Empty)
                .WithErrorCode(VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
        });
    }
}

internal sealed class AcknowledgeProtocolAdoptionCommandHandler(
    IVarietyLifecycleRepository varietyLifecycleRepository,
    IProtocolAdoptionRepository protocolAdoptionRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<AcknowledgeProtocolAdoptionCommand, Result<ProtocolAdoptionDto>>
{
    public async Task<Result<ProtocolAdoptionDto>> Handle(
        AcknowledgeProtocolAdoptionCommand request,
        CancellationToken cancellationToken)
    {
        var orchard = request.MemberOrchardId.HasValue
            ? await memberOrchardRepository.GetByIdAsync(request.MemberOrchardId.Value, cancellationToken)
            : await memberOrchardRepository.GetByOwnerIdAsync(currentUser.Id, cancellationToken);

        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ProtocolAdoptionDto>(
                MemberOrchardErrors.NotFound(request.MemberOrchardId ?? currentUser.Id));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<ProtocolAdoptionDto>(MemberOrchardErrors.OrchardInactive);
        }

        var lifecycle = await varietyLifecycleRepository.GetByIdAsync(request.VarietyLifecycleId, cancellationToken);
        if (lifecycle is null || lifecycle.Status == ProtocolLifecycleStatus.Draft)
        {
            return Result.Failure<ProtocolAdoptionDto>(VarietyLifecycleErrors.NotFound(request.VarietyLifecycleId));
        }

        if (lifecycle.Status is ProtocolLifecycleStatus.Superseded or ProtocolLifecycleStatus.Retired)
        {
            return Result.Failure<ProtocolAdoptionDto>(VarietyLifecycleErrors.AdoptionSuperseded);
        }

        var nowUtc = timeProvider.GetUtcNow();
        var adoption = await protocolAdoptionRepository.GetByLifecycleAndOrchardAsync(lifecycle.Id, orchard.Id, cancellationToken);
        var isNewAdoption = false;
        if (adoption is null)
        {
            if (lifecycle.ScopeType == ProtocolScopeType.DesignatedOrchards)
            {
                return Result.Failure<ProtocolAdoptionDto>(VarietyLifecycleErrors.AdoptionNotFound);
            }

            adoption = ProtocolAdoption.Create(lifecycle.Id, orchard.Id, nowUtc);
            isNewAdoption = true;
        }

        var oldStatus = adoption.AdoptionStatus.ToString();
        var ackResult = adoption.Acknowledge(currentUser.Id, nowUtc);
        if (ackResult.IsFailure)
        {
            return Result.Failure<ProtocolAdoptionDto>(ackResult.Error);
        }

        if (isNewAdoption)
        {
            await protocolAdoptionRepository.AddAsync(adoption, cancellationToken);
        }

        var history = ChangeHistory.Create(
            entityType: nameof(ProtocolAdoption),
            entityId: adoption.Id,
            action: isNewAdoption ? "Create" : "Update",
            changedFields: nameof(ProtocolAdoption.AdoptionStatus),
            oldValues: isNewAdoption ? null : JsonSerializer.Serialize(new { AdoptionStatus = oldStatus }),
            newValues: JsonSerializer.Serialize(new
            {
                VarietyLifecycleId = adoption.VarietyLifecycleId,
                MemberOrchardId = adoption.MemberOrchardId,
                AdoptionStatus = adoption.AdoptionStatus.ToString(),
                AcknowledgedAt = adoption.AcknowledgedAt
            }),
            reason: "Orchard owner acknowledged cooperative VietGAP protocol.",
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: nowUtc,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new ProtocolAdoptionDto(() => Convert.ToBase64String(adoption.RowVersion))
        {
            Id = adoption.Id,
            VarietyLifecycleId = adoption.VarietyLifecycleId,
            MemberOrchardId = adoption.MemberOrchardId,
            OrchardName = orchard.OrchardName,
            AdoptionStatus = adoption.AdoptionStatus,
            AssignedAt = adoption.AssignedAt,
            AcknowledgedAt = adoption.AcknowledgedAt,
            FirstAppliedCropSeasonId = adoption.FirstAppliedCropSeasonId
        });
    }
}
