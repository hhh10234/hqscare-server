using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;

internal sealed class UpdateVarietyLifecycleCommandHandler(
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
    TimeProvider timeProvider,
    ScopedProtocolPublication? scopedPublication = null)
    : IRequestHandler<UpdateVarietyLifecycleCommand, Result<VarietyLifecycleDetailResponse>>
{
    public async Task<Result<VarietyLifecycleDetailResponse>> Handle(
        UpdateVarietyLifecycleCommand request,
        CancellationToken cancellationToken)
    {
        if (request.ExpectedOrchardScopesEnabled is bool expected && expected != (scopedPublication?.Enabled == true))
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ScopeConflict);
        }

        if (scopedPublication?.Enabled == true)
        {
            var saved = await scopedPublication.SaveAsync(ProtocolPublicationProposal.From(request), cancellationToken);
            return saved.IsFailure
                ? Result.Failure<VarietyLifecycleDetailResponse>(saved.Error)
                : Result.Success(ProtocolPublicationHelper.MapToDetailDto(saved.Value.Lifecycle,
                    saved.Value.VarietyName, saved.Value.FruitTypeName, saved.Value.OrchardNames) with
                    {
                        OrchardScopesEnabled = true,
                        CanRevise = true,
                        IsCurrent = saved.Value.IsCurrent,
                        Availability = saved.Value.Availability,
                        ScopeRows = saved.Value.ScopeRows,
                    });
        }

        if (request.EffectiveTo.HasValue || request.ReviewOn.HasValue || request.ExcludedOrchardIds?.Count > 0 || request.ImpactToken is not null)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ScopeConflict);
        }

        var targetLifecycle = await varietyLifecycleRepository.GetWithStagesByIdAsync(request.Id, cancellationToken);
        if (targetLifecycle is null)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.NotFound(request.Id));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion)
            || !targetLifecycle.RowVersion.AsSpan().SequenceEqual(originalRowVersion))
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (scopedPublication is not null && (request.PublishImmediately || targetLifecycle.Status == ProtocolLifecycleStatus.Published)
            && await scopedPublication.HasFinalScopesAsync(targetLifecycle.VarietyId, cancellationToken))
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ScopeConflict);
        }

        if (targetLifecycle.Status is not (ProtocolLifecycleStatus.Draft or ProtocolLifecycleStatus.Published))
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
        }

        varietyLifecycleRepository.SetOriginalRowVersion(targetLifecycle, originalRowVersion);

        var targetOrchardsResult = await ProtocolPublicationHelper.ResolveTargetOrchardsAsync(
            request.ScopeType,
            targetLifecycle.VarietyId,
            request.DesignatedOrchardIds,
            memberOrchardRepository,
            cancellationToken);
        if (targetOrchardsResult.IsFailure)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(targetOrchardsResult.Error);
        }

        var inputProductResult = await ProtocolPublicationHelper.LoadAndValidateInputProductsAsync(
            request.Stages,
            inputProductRepository,
            cancellationToken);
        if (inputProductResult.IsFailure)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(inputProductResult.Error);
        }

        var nowUtc = timeProvider.GetUtcNow();
        var todayVn = nowUtc.ToVietnamDate();
        var oldValues = ProtocolPublicationHelper.SerializeMetadataSnapshot(targetLifecycle);
        var resolvedProtocolName = string.IsNullOrWhiteSpace(request.ProtocolName)
            ? targetLifecycle.ProtocolName
            : request.ProtocolName.Trim();
        var publishesVersion = request.PublishImmediately || targetLifecycle.Status != ProtocolLifecycleStatus.Draft;
        var resolvedStandardCode = publishesVersion ? VarietyLifecycle.CurrentStandardCode
            : request.StandardCode?.Trim() ?? targetLifecycle.StandardCode;
        var resolvedStandardVersion = publishesVersion ? VarietyLifecycle.CurrentStandardVersion
            : request.StandardVersion?.Trim() ?? targetLifecycle.StandardVersion;
        var requestedChangeSummary = string.IsNullOrWhiteSpace(request.ChangeSummary) ? null : request.ChangeSummary.Trim();
        var requestedReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var changeSummary = requestedChangeSummary ?? requestedReason ?? targetLifecycle.ChangeSummary;

        var phiValidation = ProtocolPublicationHelper.ValidatePhiTransition(targetLifecycle, request.Stages!, inputProductResult.Value);
        if (phiValidation.IsFailure)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(phiValidation.Error);
        }

        if (publishesVersion)
        {
            var isRevision = targetLifecycle.Status == ProtocolLifecycleStatus.Published;
            if (isRevision && request.EffectiveDate < targetLifecycle.EffectiveDate)
            {
                return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.EffectiveDatePrecedesCurrent);
            }

            if ((isRevision && (targetLifecycle.EffectiveDate > todayVn
                    || request.EffectiveDate == targetLifecycle.EffectiveDate
                    || !ProtocolPublicationHelper.HasSameDeliveredScope(targetLifecycle, request.ScopeType, targetOrchardsResult.Value)))
                || await varietyLifecycleRepository.HasOtherPublishedVersionOnOrAfterAsync(targetLifecycle.VarietyId,
                    targetLifecycle.Id, isRevision ? targetLifecycle.EffectiveDate : DateOnly.MinValue, cancellationToken))
            {
                return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ScopeConflict);
            }
        }

        VarietyLifecycle resultLifecycle;
        if (targetLifecycle.Status == ProtocolLifecycleStatus.Draft)
        {
            var draftUpdateResult = targetLifecycle.UpdateDraftMetadata(
                resolvedProtocolName,
                request.EffectiveDate!.Value,
                resolvedStandardCode,
                resolvedStandardVersion,
                request.TechnicalReference,
                request.ScopeType,
                changeSummary);

            if (draftUpdateResult.IsFailure)
            {
                return Result.Failure<VarietyLifecycleDetailResponse>(draftUpdateResult.Error);
            }

            var populateResult = ProtocolPublicationHelper.PopulateStages(
                targetLifecycle,
                request.Stages!,
                inputProductResult.Value);
            if (populateResult.IsFailure)
            {
                return Result.Failure<VarietyLifecycleDetailResponse>(populateResult.Error);
            }

            varietyLifecycleRepository.TrackDraftStageReplacement(targetLifecycle);

            if (request.PublishImmediately)
            {
                var approver = await userRepository.GetByIdAsync(currentUser.Id, cancellationToken);
                var publishResult = targetLifecycle.PublishDraft(
                    todayVn,
                    currentUser.Id,
                    approver?.FullName ?? "Cooperative Representative",
                    request.ApproverTechnicalTitle!,
                    request.ApproverCredentialRef!,
                    nowUtc);

                if (publishResult.IsFailure)
                {
                    return Result.Failure<VarietyLifecycleDetailResponse>(publishResult.Error);
                }
            }

            resultLifecycle = targetLifecycle;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(changeSummary))
            {
                return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ChangeSummaryRequired);
            }

            if (!targetLifecycle.IsCurrent)
            {
                var previous = await varietyLifecycleRepository.GetCurrentByVarietyAsync(targetLifecycle.VarietyId, cancellationToken);
                if (previous is not null)
                {
                    if (previous.EffectiveDate >= targetLifecycle.EffectiveDate
                        || !ProtocolPublicationHelper.HasSameDeliveredScope(previous, request.ScopeType, targetOrchardsResult.Value))
                    {
                        return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ScopeConflict);
                    }

                    if (request.EffectiveDate <= todayVn)
                    {
                        previous.Supersede();
                    }
                }
            }

            var approver = await userRepository.GetByIdAsync(currentUser.Id, cancellationToken);
            var nextResult = targetLifecycle.CreateNextPublishedVersion(
                resolvedProtocolName,
                request.EffectiveDate!.Value,
                todayVn,
                currentUser.Id,
                approver?.FullName ?? "Cooperative Representative",
                request.ApproverTechnicalTitle!,
                request.ApproverCredentialRef!,
                nowUtc,
                changeSummary,
                resolvedStandardCode,
                resolvedStandardVersion,
                request.TechnicalReference,
                request.ScopeType);

            if (nextResult.IsFailure)
            {
                return Result.Failure<VarietyLifecycleDetailResponse>(nextResult.Error);
            }

            resultLifecycle = nextResult.Value;
            var populateResult = ProtocolPublicationHelper.PopulateStages(
                resultLifecycle,
                request.Stages!,
                inputProductResult.Value);
            if (populateResult.IsFailure)
            {
                return Result.Failure<VarietyLifecycleDetailResponse>(populateResult.Error);
            }

            await varietyLifecycleRepository.AddAsync(resultLifecycle, cancellationToken);
        }

        await ProtocolPublicationHelper.IssueAdoptionsAndNotificationsAsync(
            resultLifecycle,
            targetOrchardsResult.Value,
            protocolAdoptionRepository,
            notificationRepository,
            nowUtc,
            cancellationToken);

        var history = ChangeHistory.Create(
            entityType: nameof(VarietyLifecycle),
            entityId: resultLifecycle.Id,
            action: "Update",
            changedFields: null,
            oldValues: oldValues,
            newValues: ProtocolPublicationHelper.SerializeMetadataSnapshot(resultLifecycle),
            reason: requestedReason ?? requestedChangeSummary,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: nowUtc,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        var variety = await varietyQueries.GetByIdAsync(resultLifecycle.VarietyId, cancellationToken);
        var orchardNameMap = targetOrchardsResult.Value.ToDictionary(o => o.Id, o => o.OrchardName);

        return Result.Success(ProtocolPublicationHelper.MapToDetailDto(
            resultLifecycle,
            variety?.Name ?? string.Empty,
            variety?.FruitTypeName ?? string.Empty,
            orchardNameMap));
    }
}
