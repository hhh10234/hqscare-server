using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;

internal sealed class AcknowledgeProtocolAdoptionCommandHandler(
    IVarietyLifecycleRepository varietyLifecycleRepository,
    IProtocolAdoptionRepository protocolAdoptionRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<AcknowledgeProtocolAdoptionCommand, Result<ProtocolAdoptionResponse>>
{
    public async Task<Result<ProtocolAdoptionResponse>> Handle(
        AcknowledgeProtocolAdoptionCommand request,
        CancellationToken cancellationToken)
    {
        var orchard = request.MemberOrchardId.HasValue
            ? await memberOrchardRepository.GetByIdAsync(request.MemberOrchardId.Value, cancellationToken)
            : await memberOrchardRepository.GetByOwnerIdAsync(currentUser.Id, cancellationToken);

        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ProtocolAdoptionResponse>(
                MemberOrchardErrors.NotFound(request.MemberOrchardId ?? currentUser.Id));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<ProtocolAdoptionResponse>(MemberOrchardErrors.OrchardInactive);
        }

        var lifecycle = await varietyLifecycleRepository.GetByIdAsync(request.VarietyLifecycleId, cancellationToken);
        if (lifecycle is null || lifecycle.Status == ProtocolLifecycleStatus.Draft)
        {
            return Result.Failure<ProtocolAdoptionResponse>(VarietyLifecycleErrors.NotFound(request.VarietyLifecycleId));
        }

        if (lifecycle.Status is ProtocolLifecycleStatus.Superseded or ProtocolLifecycleStatus.Retired)
        {
            return Result.Failure<ProtocolAdoptionResponse>(VarietyLifecycleErrors.AdoptionSuperseded);
        }

        var nowUtc = timeProvider.GetUtcNow();
        var adoption = await protocolAdoptionRepository.GetByLifecycleAndOrchardAsync(lifecycle.Id, orchard.Id, cancellationToken);
        var isNewAdoption = false;
        if (adoption is null)
        {
            if (lifecycle.ScopeType == ProtocolScopeType.DesignatedOrchards)
            {
                return Result.Failure<ProtocolAdoptionResponse>(VarietyLifecycleErrors.AdoptionNotFound);
            }

            adoption = ProtocolAdoption.Create(lifecycle.Id, orchard.Id, nowUtc);
            isNewAdoption = true;
        }

        var oldStatus = adoption.AdoptionStatus.ToString();
        var ackResult = adoption.Acknowledge(currentUser.Id, nowUtc);
        if (ackResult.IsFailure)
        {
            return Result.Failure<ProtocolAdoptionResponse>(ackResult.Error);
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

        return Result.Success(new ProtocolAdoptionResponse(() => Convert.ToBase64String(adoption.RowVersion))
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
