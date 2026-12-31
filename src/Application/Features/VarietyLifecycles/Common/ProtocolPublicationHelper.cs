using System.Text.Json;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.Services;

namespace HQSCare.Application.Features.VarietyLifecycles.Common;

internal static class ProtocolPublicationHelper
{
    public static Result ValidatePhiTransition(
        VarietyLifecycle previous,
        IEnumerable<CreateLifecycleStageInput> stages,
        IReadOnlyDictionary<Guid, InputProduct> products)
    {
        var existing = previous.Stages
            .SelectMany(stage => stage.SeasonalStages.SelectMany(seasonal => seasonal.CareActions
                .Where(PhiScheduleRules.RequiresReview)
                .Select(action => (StageOrder: stage.StageOrder, SeasonalOrder: seasonal.StageOrder, Action: action))))
            .ToArray();
        var remaining = stages.SelectMany(stage => (stage.SeasonalStages ?? [])
            .SelectMany(seasonal => (seasonal.CareActions ?? []).Select(action =>
                (StageOrder: stage.StageOrder, SeasonalOrder: seasonal.StageOrder, Action: action)))).ToList();
        var published = previous.Status == ProtocolLifecycleStatus.Published;
        var insufficient = false;

        // Match actions that retain their stage and name before looking for renamed or moved actions.
        foreach (var prior in existing.OrderByDescending(prior => remaining.Any(next =>
            next.StageOrder == prior.StageOrder && next.SeasonalOrder == prior.SeasonalOrder
            && SameActionName(next.Action, prior.Action))))
        {
            var candidates = remaining.Where(next => SameActionName(next.Action, prior.Action)
                || (prior.Action.DefaultInputProductId.HasValue && prior.Action.DefaultInputProductId == next.Action.DefaultInputProductId)
                || (prior.Action.VietGapCriterionCode is { } criterion
                    && string.Equals(criterion, next.Action.VietGapCriterionCode?.Trim(), StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            var sameLocation = candidates.Where(next => next.StageOrder == prior.StageOrder && next.SeasonalOrder == prior.SeasonalOrder)
                .ToArray();
            var sameName = sameLocation.Where(next => SameActionName(next.Action, prior.Action)).ToArray();
            var matches = sameName.Length > 0 ? sameName : sameLocation.Length > 0 ? sameLocation : candidates;
            if (matches.Length == 0)
            {
                insufficient |= published;
                continue;
            }

            var priorCutoff = Math.Max(prior.Action.PreHarvestCutoffDays ?? 0, prior.Action.ProtocolProductPhiDays ?? 0);
            var preserved = false;
            foreach (var match in matches)
            {
                var next = match.Action;
                var product = next.DefaultInputProductId is { } id ? products[id] : null;
                var nextCutoff = Math.Max(next.PreHarvestCutoffDays ?? 0, product?.PreHarvestIntervalDays ?? 0);
                if (nextCutoff < priorCutoff)
                {
                    return Result.Failure(CropSeasonErrors.PhiShorteningForbidden);
                }

                if (published && !PreservesPublishedBasis(prior.Action, next, product))
                {
                    insufficient = true;
                    continue;
                }

                if (!preserved)
                {
                    remaining.Remove(match);
                    preserved = true;
                }
            }

            insufficient |= !preserved;
        }

        return insufficient ? Result.Failure(CropSeasonErrors.PhiEvidenceInsufficient) : Result.Success();
    }

    private static bool SameActionName(CreateCareActionInput input, CareAction existing) =>
        string.Equals(input.CareType?.Trim(), existing.CareType, StringComparison.OrdinalIgnoreCase);

    private static bool PreservesPublishedBasis(CareAction prior, CreateCareActionInput next, InputProduct? product)
    {
        if (next.EnforcementLevel > prior.EnforcementLevel || prior.DefaultInputProductId != next.DefaultInputProductId)
        {
            return false;
        }

        if (product is null)
        {
            return prior.PreHarvestCutoffDays is null || next.PreHarvestCutoffDays.HasValue;
        }

        return prior.DefaultQuantity == next.DefaultQuantity
            && SameOptionalText(prior.RecommendedDosage, next.RecommendedDosage)
            && SameOptionalText(prior.Instructions, next.Instructions)
            && (prior.ProtocolProductBasis is null || string.Equals(prior.ProtocolProductRegistrationCode,
                product.RegistrationCode, StringComparison.OrdinalIgnoreCase));
    }

    private static bool SameOptionalText(string? prior, string? next) =>
        string.Equals(prior, string.IsNullOrWhiteSpace(next) ? null : next.Trim(), StringComparison.Ordinal);

    public static async Task<Result<Dictionary<Guid, InputProduct>>> LoadAndValidateInputProductsAsync(
        IEnumerable<CreateLifecycleStageInput>? stages,
        IInputProductRepository inputProductRepository,
        CancellationToken ct)
    {
        var map = new Dictionary<Guid, InputProduct>();
        var productIds = stages?
            .SelectMany(s => s.SeasonalStages ?? [])
            .SelectMany(ss => ss.CareActions ?? [])
            .Where(ca => ca.DefaultInputProductId.HasValue)
            .Select(ca => ca.DefaultInputProductId!.Value)
            .Distinct()
            .ToList() ?? [];

        foreach (var productId in productIds)
        {
            var product = await inputProductRepository.GetTrackedByIdAsync(productId, ct);
            if (product is null)
            {
                return Result.Failure<Dictionary<Guid, InputProduct>>(InputProductErrors.NotFound(productId));
            }

            if (product.VietGapPermittedStatus == VietGapPermittedStatus.Prohibited)
            {
                return Result.Failure<Dictionary<Guid, InputProduct>>(VarietyLifecycleErrors.ProhibitedInputProduct);
            }

            map[productId] = product;
        }

        return Result.Success(map);
    }

    public static Result PopulateStages(
        VarietyLifecycle lifecycle,
        IEnumerable<CreateLifecycleStageInput> stages,
        IReadOnlyDictionary<Guid, InputProduct> inputProductMap)
    {
        foreach (var stageInput in stages.OrderBy(s => s.StageOrder))
        {
            var stageResult = lifecycle.AddLifecycleStage(
                stageInput.StageOrder!.Value,
                stageInput.StageName!,
                stageInput.TechnicalGuidance,
                stageInput.Description,
                stageInput.VietGapClauseRef);

            if (stageResult.IsFailure)
            {
                return Result.Failure(stageResult.Error);
            }

            var stageEntity = stageResult.Value;

            foreach (var seasonalInput in (stageInput.SeasonalStages ?? []).OrderBy(ss => ss.StageOrder))
            {
                var seasonalResult = stageEntity.AddSeasonalStage(
                    seasonalInput.StageOrder!.Value,
                    seasonalInput.StageName!,
                    seasonalInput.ExpectedDurationDays,
                    seasonalInput.Description,
                    seasonalInput.TransitionCriteria,
                    seasonalInput.VietGapClauseRef);

                if (seasonalResult.IsFailure)
                {
                    return Result.Failure(seasonalResult.Error);
                }

                var seasonalEntity = seasonalResult.Value;

                foreach (var actionInput in seasonalInput.CareActions ?? [])
                {
                    var recurrence = Enum.Parse<CareActionRecurrence>(actionInput.Recurrence!, ignoreCase: true);
                    InputProduct? inputProduct = null;
                    if (actionInput.DefaultInputProductId.HasValue)
                    {
                        inputProduct = inputProductMap[actionInput.DefaultInputProductId.Value];
                    }

                    var actionResult = seasonalEntity.AddCareAction(
                        actionInput.CareType!,
                        recurrence,
                        actionInput.CycleIntervalDays,
                        actionInput.Milestone,
                        actionInput.Instructions,
                        actionInput.DefaultInputProductId,
                        actionInput.DefaultQuantity,
                        inputProduct,
                        actionInput.EnforcementLevel,
                        actionInput.VietGapCriterionCode,
                        actionInput.AllowedToleranceDays,
                        actionInput.RecommendedDosage,
                        actionInput.PreHarvestCutoffDays);

                    if (actionResult.IsFailure)
                    {
                        return Result.Failure(actionResult.Error);
                    }

                    if (inputProduct is not null)
                    {
                        if (actionInput.PreHarvestCutoffDays is { } cutoff && cutoff < inputProduct.PreHarvestIntervalDays)
                        {
                            return Result.Failure(CropSeasonErrors.PhiShorteningForbidden);
                        }

                        actionResult.Value.PinProductBasis(inputProduct);
                    }
                }
            }
        }

        return lifecycle.Validate();
    }

    public static async Task<Result<IReadOnlyList<MemberOrchard>>> ResolveTargetOrchardsAsync(
        ProtocolScopeType scopeType,
        Guid varietyId,
        IReadOnlyList<Guid>? designatedOrchardIds,
        IMemberOrchardRepository orchardRepository,
        CancellationToken ct)
    {
        if (scopeType == ProtocolScopeType.DesignatedOrchards)
        {
            if (designatedOrchardIds is null || designatedOrchardIds.Count == 0)
            {
                return Result.Failure<IReadOnlyList<MemberOrchard>>(VarietyLifecycleErrors.DesignatedOrchardsRequired);
            }

            var distinctIds = designatedOrchardIds.Where(id => id != Guid.Empty).Distinct().ToList();
            if (distinctIds.Count != designatedOrchardIds.Count || distinctIds.Count == 0)
            {
                return Result.Failure<IReadOnlyList<MemberOrchard>>(VarietyLifecycleErrors.DesignatedOrchardsRequired);
            }

            var orchards = await orchardRepository.GetByIdsAsync(distinctIds, ct);
            if (orchards.Count != distinctIds.Count)
            {
                var foundIds = orchards.Select(o => o.Id).ToHashSet();
                var missingId = distinctIds.First(id => !foundIds.Contains(id));
                return Result.Failure<IReadOnlyList<MemberOrchard>>(MemberOrchardErrors.NotFound(missingId));
            }

            var inactive = orchards.FirstOrDefault(o => o.Status != OrchardStatus.Active);
            if (inactive is not null)
            {
                return Result.Failure<IReadOnlyList<MemberOrchard>>(MemberOrchardErrors.OrchardInactive);
            }

            return Result.Success(orchards);
        }

        var allWithVariety = await orchardRepository.GetActiveOrchardsByVarietyAsync(varietyId, ct);
        return Result.Success(allWithVariety);
    }

    public static bool HasSameDeliveredScope(
        VarietyLifecycle previous,
        ProtocolScopeType scopeType,
        IReadOnlyList<MemberOrchard> orchards)
    {
        if (previous.ScopeType != scopeType || previous.ApprovedAt is null)
        {
            return false;
        }

        var delivered = previous.Adoptions.Where(adoption => ProtocolEligibility.IsDelivered(previous, adoption))
            .Select(adoption => adoption.MemberOrchardId).ToHashSet();
        return delivered.Count == previous.Adoptions.Count && delivered.SetEquals(orchards.Select(orchard => orchard.Id));
    }

    public static async Task IssueAdoptionsAndNotificationsAsync(
        VarietyLifecycle lifecycle,
        IReadOnlyList<MemberOrchard> targetOrchards,
        IProtocolAdoptionRepository adoptionRepository,
        INotificationRepository notificationRepository,
        DateTimeOffset nowUtc,
        CancellationToken ct,
        bool scopedPublication = false, DateOnly? grantedOn = null)
    {
        if (lifecycle.Status != ProtocolLifecycleStatus.Published || targetOrchards.Count == 0)
        {
            return;
        }

        var existingAdoptions = await adoptionRepository.GetByLifecycleIdAsync(lifecycle.Id, ct);
        var existingOrchardIds = existingAdoptions.Select(a => a.MemberOrchardId).ToHashSet();

        var newAdoptions = new List<ProtocolAdoption>();
        var notifications = new List<Notification>();

        foreach (var orchard in targetOrchards)
        {
            if (!existingOrchardIds.Contains(orchard.Id))
            {
                newAdoptions.Add(ProtocolAdoption.Create(lifecycle.Id, orchard.Id, nowUtc));
            }

            var shouldNotify = lifecycle.IsCurrent || (scopedPublication && !existingOrchardIds.Contains(orchard.Id));
            if (shouldNotify && orchard.OwnerId.HasValue && orchard.OwnerId.Value != Guid.Empty)
            {
                var content = scopedPublication
                    ? $"Cooperative VietGAP protocol '{lifecycle.ProtocolCode} - {lifecycle.ProtocolName}' (v{lifecycle.Version}, standard {lifecycle.StandardCode}) is assigned to your orchard from {grantedOn ?? lifecycle.EffectiveDate:yyyy-MM-dd}. Please review and acknowledge when effective."
                    : $"Cooperative VietGAP protocol '{lifecycle.ProtocolCode} - {lifecycle.ProtocolName}' (v{lifecycle.Version}, standard {lifecycle.StandardCode}) is active from {lifecycle.EffectiveDate:yyyy-MM-dd}. Please review and acknowledge.";
                var dedupKey = $"protocol-published:{lifecycle.Id}:{orchard.OwnerId.Value}";
                notifications.Add(Notification.Create(
                    orchard.OwnerId.Value,
                    "ProtocolPublished",
                    content,
                    nowUtc,
                    referenceRecordType: null,
                    referenceRecordId: lifecycle.Id,
                    deduplicationKey: dedupKey));
            }
        }

        if (newAdoptions.Count > 0)
        {
            await adoptionRepository.AddRangeAsync(newAdoptions, ct);
        }

        if (notifications.Count > 0)
        {
            await notificationRepository.AddRangeAsync(notifications, ct);
        }
    }

    public static VarietyLifecycleDetailResponse MapToDetailDto(
        VarietyLifecycle lifecycle,
        string varietyName,
        string fruitTypeName,
        IReadOnlyDictionary<Guid, string>? orchardNames = null)
    {
        var stagesDto = lifecycle.Stages
            .OrderBy(s => s.StageOrder)
            .Select(s => new LifecycleStageResponse
            {
                Id = s.Id,
                StageOrder = s.StageOrder,
                StageName = s.StageName,
                TechnicalGuidance = s.TechnicalGuidance,
                Description = s.Description,
                VietGapClauseRef = s.VietGapClauseRef,
                SeasonalStages = s.SeasonalStages
                    .OrderBy(ss => ss.StageOrder)
                    .Select(ss => new SeasonalStageResponse
                    {
                        Id = ss.Id,
                        StageOrder = ss.StageOrder,
                        StageName = ss.StageName,
                        ExpectedDurationDays = ss.ExpectedDurationDays,
                        Description = ss.Description,
                        TransitionCriteria = ss.TransitionCriteria,
                        VietGapClauseRef = ss.VietGapClauseRef,
                        CareActions = ss.CareActions
                            .Select(ca => new CareActionResponse
                            {
                                Id = ca.Id,
                                CareType = ca.CareType,
                                Recurrence = ca.Recurrence,
                                CycleIntervalDays = ca.CycleIntervalDays,
                                Milestone = ca.Milestone,
                                Instructions = ca.Instructions,
                                DefaultInputProductId = ca.DefaultInputProductId,
                                DefaultInputProductName = ca.DefaultInputProduct?.ProductName,
                                DefaultInputProductRegistrationCode = ca.ProtocolProductBasis is not null
                                    ? ca.ProtocolProductRegistrationCode : ca.DefaultInputProduct?.RegistrationCode,
                                DefaultInputProductVietGapStatus = ca.DefaultInputProduct?.VietGapPermittedStatus,
                                PreHarvestIntervalDays = ca.ProtocolProductPhiDays ?? ca.DefaultInputProduct?.PreHarvestIntervalDays,
                                DefaultQuantity = ca.DefaultQuantity,
                                EnforcementLevel = ca.EnforcementLevel,
                                VietGapCriterionCode = ca.VietGapCriterionCode,
                                AllowedToleranceDays = ca.AllowedToleranceDays,
                                RecommendedDosage = ca.RecommendedDosage,
                                PreHarvestCutoffDays = ca.PreHarvestCutoffDays,
                                ProtocolProductBasis = ca.ProtocolProductBasis
                            })
                            .ToList()
                    })
                    .ToList()
            })
            .ToList();

        var adoptions = lifecycle.Adoptions
            .Select(a => new ProtocolAdoptionSummaryResponse
            {
                Id = a.Id,
                MemberOrchardId = a.MemberOrchardId,
                OrchardName = orchardNames != null && orchardNames.TryGetValue(a.MemberOrchardId, out var name)
                    ? name
                    : a.MemberOrchard?.OrchardName ?? string.Empty,
                AdoptionStatus = a.AdoptionStatus,
                AcknowledgmentSource = a.AcknowledgmentSource,
                AssignedAt = a.AssignedAt,
                AcknowledgedAt = a.AcknowledgedAt,
                FirstAppliedCropSeasonId = a.FirstAppliedCropSeasonId
            })
            .ToList();

        return new VarietyLifecycleDetailResponse(() => Convert.ToBase64String(lifecycle.RowVersion))
        {
            Id = lifecycle.Id,
            VarietyId = lifecycle.VarietyId,
            VarietyName = varietyName,
            FruitTypeName = fruitTypeName,
            ProtocolCode = lifecycle.ProtocolCode,
            ProtocolName = lifecycle.ProtocolName,
            Version = lifecycle.Version,
            EffectiveDate = lifecycle.EffectiveDate,
            EffectiveTo = lifecycle.EffectiveTo,
            ReviewOn = lifecycle.ReviewOn,
            BaseLifecycleId = lifecycle.BaseLifecycleId,
            IsCurrent = lifecycle.IsCurrent,
            Status = lifecycle.Status,
            StandardCode = lifecycle.StandardCode,
            StandardVersion = lifecycle.StandardVersion,
            TechnicalReference = lifecycle.TechnicalReference,
            ScopeType = lifecycle.ScopeType,
            ApproverFullName = lifecycle.ApproverFullName,
            ApproverTechnicalTitle = lifecycle.ApproverTechnicalTitle,
            ApproverCredentialRef = lifecycle.ApproverCredentialRef,
            ApprovedAt = lifecycle.ApprovedAt,
            ChangeSummary = lifecycle.ChangeSummary,
            Adoptions = adoptions,
            Stages = stagesDto
        };
    }

    public static string SerializeMetadataSnapshot(VarietyLifecycle lifecycle) =>
        JsonSerializer.Serialize(new
        {
            protocolCode = lifecycle.ProtocolCode,
            protocolName = lifecycle.ProtocolName,
            version = lifecycle.Version,
            effectiveDate = lifecycle.EffectiveDate,
            status = lifecycle.Status.ToString(),
            standardCode = lifecycle.StandardCode,
            standardVersion = lifecycle.StandardVersion,
            scopeType = lifecycle.ScopeType.ToString(),
            approverTechnicalTitle = lifecycle.ApproverTechnicalTitle,
            approverCredentialRef = lifecycle.ApproverCredentialRef,
            changeSummary = lifecycle.ChangeSummary
        });
}
