using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.MemberOrchards;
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
    IMemberOrchardQueries memberOrchardQueries,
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
        var selectedId = request.MemberOrchardId;
        if (!selectedId.HasValue)
        {
            var owned = await memberOrchardQueries.GetOwnedPagedAsync(
                currentUser.Id, 1, 1, null, cancellationToken);
            if (owned.Metadata.TotalCount > 1)
            {
                var legacyOrchard = await memberOrchardRepository.GetByOwnerIdAsync(currentUser.Id, cancellationToken);
                if (legacyOrchard is null)
                {
                    return Result.Failure<ProtocolAdoptionResponse>(MemberOrchardErrors.SelectionRequired);
                }

                selectedId = legacyOrchard.Id;
            }
            else
            {
                selectedId = owned.Items.SingleOrDefault()?.Id;
            }
        }

        var orchard = selectedId.HasValue
            ? await memberOrchardRepository.GetByIdAsync(selectedId.Value, cancellationToken)
            : null;

        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ProtocolAdoptionResponse>(
                MemberOrchardErrors.NotFound(request.MemberOrchardId ?? currentUser.Id));
        }

        if (!await varietyLifecycleRepository.IsVisibleToOrchardAsync(request.VarietyLifecycleId, orchard.Id, cancellationToken))
        {
            return Result.Failure<ProtocolAdoptionResponse>(VarietyLifecycleErrors.NotFound(request.VarietyLifecycleId));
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

        var adoption = await protocolAdoptionRepository.GetByLifecycleAndOrchardAsync(lifecycle.Id, orchard.Id, cancellationToken);
        if (adoption is null || adoption.AssignedAt != lifecycle.ApprovedAt)
        {
            return Result.Failure<ProtocolAdoptionResponse>(VarietyLifecycleErrors.AdoptionNotFound);
        }

        if (lifecycle.Status is ProtocolLifecycleStatus.Superseded or ProtocolLifecycleStatus.Retired
            || adoption.AdoptionStatus == ProtocolAdoptionStatus.Superseded)
        {
            return Result.Failure<ProtocolAdoptionResponse>(VarietyLifecycleErrors.AdoptionSuperseded);
        }

        var nowUtc = timeProvider.GetUtcNow();
        var today = nowUtc.ToVietnamDate();
        var eligibility = ProtocolEligibility.CheckEffectiveDate(lifecycle, today);
        if (eligibility.IsFailure)
        {
            return Result.Failure<ProtocolAdoptionResponse>(eligibility.Error);
        }

        var current = await varietyLifecycleRepository.CheckCurrentForOrchardAsync(lifecycle, orchard.Id, today, cancellationToken);
        if (current.IsFailure)
        {
            var error = current.Error == CropSeasonErrors.ProtocolNotEffective
                ? VarietyLifecycleErrors.AdoptionSuperseded : current.Error;
            return Result.Failure<ProtocolAdoptionResponse>(error);
        }

        var oldStatus = adoption.AdoptionStatus.ToString();
        var ackResult = adoption.Acknowledge(currentUser.Id, nowUtc);
        if (ackResult.IsFailure)
        {
            return Result.Failure<ProtocolAdoptionResponse>(ackResult.Error);
        }

        if (oldStatus != adoption.AdoptionStatus.ToString())
        {
            var history = ChangeHistory.Create(
                entityType: nameof(ProtocolAdoption),
                entityId: adoption.Id,
                action: "Update",
                changedFields: nameof(ProtocolAdoption.AdoptionStatus),
                oldValues: JsonSerializer.Serialize(new { AdoptionStatus = oldStatus }),
                newValues: JsonSerializer.Serialize(new
                {
                    adoption.VarietyLifecycleId,
                    adoption.MemberOrchardId,
                    AdoptionStatus = adoption.AdoptionStatus.ToString(),
                    adoption.AcknowledgedAt
                }),
                reason: "Orchard owner acknowledged cooperative VietGAP protocol.",
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: nowUtc,
                clientIp: clientIpProvider.ClientIp);

            await changeHistoryRepository.AddAsync(history, cancellationToken);
        }

        return Result.Success(new ProtocolAdoptionResponse(() => Convert.ToBase64String(adoption.RowVersion))
        {
            Id = adoption.Id,
            VarietyLifecycleId = adoption.VarietyLifecycleId,
            MemberOrchardId = adoption.MemberOrchardId,
            OrchardName = orchard.OrchardName,
            AdoptionStatus = adoption.AdoptionStatus,
            AcknowledgmentSource = adoption.AcknowledgmentSource ?? ProtocolAcknowledgmentSource.UnknownLegacy,
            AssignedAt = adoption.AssignedAt,
            AcknowledgedAt = adoption.AcknowledgedAt,
            FirstAppliedCropSeasonId = adoption.FirstAppliedCropSeasonId
        });
    }
}
