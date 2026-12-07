using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;

internal sealed class CreateVarietyLifecycleCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IVarietyLifecycleRepository varietyLifecycleRepository,
    IProtocolAdoptionRepository protocolAdoptionRepository,
    IVarietyQueries varietyQueries,
    IInputProductRepository inputProductRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider timeProvider)
    : IRequestHandler<CreateVarietyLifecycleCommand, Result<CreateVarietyLifecycleResponseDto>>
{
    public async Task<Result<CreateVarietyLifecycleResponseDto>> Handle(
        CreateVarietyLifecycleCommand request,
        CancellationToken cancellationToken)
    {
        var varietyId = request.VarietyId!.Value;
        var existing = await varietyLifecycleRepository.ExistsByVarietyAsync(varietyId, cancellationToken);
        if (existing)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(VarietyLifecycleErrors.ActiveLifecycleAlreadyExists);
        }

        var variety = await varietyQueries.GetByIdAsync(varietyId, cancellationToken);
        if (variety is null)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(VarietyErrors.NotFound(varietyId));
        }

        var targetOrchardsResult = await ProtocolPublicationHelper.ResolveTargetOrchardsAsync(
            request.ScopeType,
            varietyId,
            request.DesignatedOrchardIds,
            memberOrchardRepository,
            cancellationToken);
        if (targetOrchardsResult.IsFailure)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(targetOrchardsResult.Error);
        }

        var inputProductResult = await ProtocolPublicationHelper.LoadAndValidateInputProductsAsync(
            request.Stages,
            inputProductRepository,
            cancellationToken);
        if (inputProductResult.IsFailure)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(inputProductResult.Error);
        }

        var nowUtc = timeProvider.GetUtcNow();
        var todayVn = timeProvider.GetVietnamToday();
        var standardCode = request.PublishImmediately || string.IsNullOrWhiteSpace(request.StandardCode)
            ? VarietyLifecycle.CurrentStandardCode
            : request.StandardCode.Trim();
        var standardVersion = request.PublishImmediately || string.IsNullOrWhiteSpace(request.StandardVersion)
            ? VarietyLifecycle.CurrentStandardVersion
            : request.StandardVersion.Trim();

        Result<VarietyLifecycle> lifecycleResult;
        if (request.PublishImmediately)
        {
            var approver = await userRepository.GetByIdAsync(currentUser.Id, cancellationToken);
            var approverName = approver?.FullName ?? "Cooperative Representative";

            lifecycleResult = VarietyLifecycle.CreatePublished(
                varietyId,
                request.ProtocolCode!,
                request.ProtocolName!,
                request.EffectiveDate!.Value,
                todayVn,
                currentUser.Id,
                approverName,
                request.ApproverTechnicalTitle!,
                request.ApproverCredentialRef!,
                nowUtc,
                standardCode,
                standardVersion,
                request.TechnicalReference,
                request.ScopeType,
                request.ChangeSummary);
        }
        else
        {
            lifecycleResult = VarietyLifecycle.CreateDraft(
                varietyId,
                request.ProtocolCode!,
                request.ProtocolName!,
                request.EffectiveDate!.Value,
                standardCode,
                standardVersion,
                request.TechnicalReference,
                request.ScopeType,
                request.ChangeSummary);
        }

        if (lifecycleResult.IsFailure)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(lifecycleResult.Error);
        }

        var lifecycle = lifecycleResult.Value;
        var populateResult = ProtocolPublicationHelper.PopulateStages(
            lifecycle,
            request.Stages!,
            inputProductResult.Value);
        if (populateResult.IsFailure)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(populateResult.Error);
        }

        await varietyLifecycleRepository.AddAsync(lifecycle, cancellationToken);

        await ProtocolPublicationHelper.IssueAdoptionsAndNotificationsAsync(
            lifecycle,
            targetOrchardsResult.Value,
            protocolAdoptionRepository,
            notificationRepository,
            nowUtc,
            cancellationToken);

        var history = ChangeHistory.Create(
            entityType: nameof(VarietyLifecycle),
            entityId: lifecycle.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: ProtocolPublicationHelper.SerializeMetadataSnapshot(lifecycle),
            reason: lifecycle.ChangeSummary,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: nowUtc,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CreateVarietyLifecycleResponseDto(() => Convert.ToBase64String(lifecycle.RowVersion))
        {
            Id = lifecycle.Id,
            VarietyId = lifecycle.VarietyId,
            ProtocolCode = lifecycle.ProtocolCode,
            ProtocolName = lifecycle.ProtocolName,
            Version = lifecycle.Version,
            EffectiveDate = lifecycle.EffectiveDate,
            IsCurrent = lifecycle.IsCurrent,
            Status = lifecycle.Status
        });
    }
}
