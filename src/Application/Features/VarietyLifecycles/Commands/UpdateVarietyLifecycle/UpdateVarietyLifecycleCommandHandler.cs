using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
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
    IVarietyQueries varietyQueries,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateVarietyLifecycleCommand, Result<VarietyLifecycleDetailDto>>
{
    public async Task<Result<VarietyLifecycleDetailDto>> Handle(
        UpdateVarietyLifecycleCommand request,
        CancellationToken cancellationToken)
    {
        var orchard = await memberOrchardRepository.GetByOwnerIdAsync(currentUser.Id, cancellationToken);
        if (orchard is null)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(MemberOrchardErrors.NotFound(currentUser.Id));
        }

        if (orchard.Status == OrchardStatus.Inactive)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(MemberOrchardErrors.OrchardInactive);
        }

        var targetLifecycle = await varietyLifecycleRepository.GetWithStagesByIdAsync(request.Id, cancellationToken);
        if (targetLifecycle is null || targetLifecycle.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(VarietyLifecycleErrors.NotFound(request.Id));
        }

        if (!targetLifecycle.IsCurrent)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion)
            || !targetLifecycle.RowVersion.AsSpan().SequenceEqual(originalRowVersion))
        {
            return Result.Failure<VarietyLifecycleDetailDto>(CommonErrors.ConcurrencyConflict);
        }

        varietyLifecycleRepository.SetOriginalRowVersion(targetLifecycle, originalRowVersion);

        var inventoryItemMap = new Dictionary<Guid, InventoryItem>();
        var itemIds = request.Stages?
            .SelectMany(s => s.SeasonalStages ?? [])
            .SelectMany(ss => ss.CareActions ?? [])
            .Where(ca => ca.DefaultInventoryItemId.HasValue)
            .Select(ca => ca.DefaultInventoryItemId!.Value)
            .Distinct()
            .ToList() ?? [];

        foreach (var itemId in itemIds)
        {
            var item = await inventoryItemRepository.GetByIdAsync(itemId, cancellationToken);
            if (item is null || item.MemberOrchardId != orchard.Id)
            {
                return Result.Failure<VarietyLifecycleDetailDto>(InventoryItemErrors.NotFound(itemId));
            }

            inventoryItemMap[itemId] = item;
        }

        var nextResult = targetLifecycle.CreateNextVersion(request.EffectiveDate!.Value);
        if (nextResult.IsFailure)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(nextResult.Error);
        }

        var newLifecycle = nextResult.Value;

        foreach (var stageInput in request.Stages!.OrderBy(s => s.StageOrder))
        {
            var stageResult = newLifecycle.AddLifecycleStage(
                stageInput.StageOrder!.Value,
                stageInput.StageName!,
                stageInput.TechnicalGuidance);

            if (stageResult.IsFailure)
            {
                return Result.Failure<VarietyLifecycleDetailDto>(stageResult.Error);
            }

            var stageEntity = stageResult.Value;

            foreach (var seasonalInput in (stageInput.SeasonalStages ?? []).OrderBy(ss => ss.StageOrder))
            {
                var seasonalResult = stageEntity.AddSeasonalStage(
                    seasonalInput.StageOrder!.Value,
                    seasonalInput.StageName!);

                if (seasonalResult.IsFailure)
                {
                    return Result.Failure<VarietyLifecycleDetailDto>(seasonalResult.Error);
                }

                var seasonalEntity = seasonalResult.Value;

                foreach (var actionInput in seasonalInput.CareActions ?? [])
                {
                    var recurrence = Enum.Parse<CareActionRecurrence>(actionInput.Recurrence!, ignoreCase: true);
                    InventoryItem? inventoryItem = null;
                    if (actionInput.DefaultInventoryItemId.HasValue)
                    {
                        inventoryItem = inventoryItemMap[actionInput.DefaultInventoryItemId.Value];
                    }

                    var actionResult = seasonalEntity.AddCareAction(
                        actionInput.CareType!,
                        recurrence,
                        actionInput.CycleIntervalDays,
                        actionInput.Milestone,
                        actionInput.Instructions,
                        actionInput.DefaultInventoryItemId,
                        actionInput.DefaultQuantity,
                        inventoryItem);

                    if (actionResult.IsFailure)
                    {
                        return Result.Failure<VarietyLifecycleDetailDto>(actionResult.Error);
                    }
                }
            }
        }

        var validateResult = newLifecycle.Validate();
        if (validateResult.IsFailure)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(validateResult.Error);
        }

        await varietyLifecycleRepository.AddAsync(newLifecycle, cancellationToken);

        var oldValues = JsonSerializer.Serialize(new
        {
            version = targetLifecycle.Version,
            effectiveDate = targetLifecycle.EffectiveDate
        });

        var newValues = JsonSerializer.Serialize(new
        {
            version = newLifecycle.Version,
            effectiveDate = newLifecycle.EffectiveDate
        });

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

        var history = ChangeHistory.Create(
            entityType: "VarietyLifecycle",
            entityId: newLifecycle.Id,
            action: "Update",
            changedFields: null,
            oldValues: oldValues,
            newValues: newValues,
            reason: reason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        var variety = await varietyQueries.GetByIdAsync(newLifecycle.VarietyId, cancellationToken);

        var stagesDto = newLifecycle.Stages.OrderBy(s => s.StageOrder).Select(s => new LifecycleStageDto
        {
            Id = s.Id,
            StageOrder = s.StageOrder,
            StageName = s.StageName,
            TechnicalGuidance = s.TechnicalGuidance,
            SeasonalStages = s.SeasonalStages.OrderBy(ss => ss.StageOrder).Select(ss => new SeasonalStageDto
            {
                Id = ss.Id,
                StageOrder = ss.StageOrder,
                StageName = ss.StageName,
                CareActions = ss.CareActions.Select(ca => new CareActionDto
                {
                    Id = ca.Id,
                    CareType = ca.CareType,
                    Recurrence = ca.Recurrence,
                    CycleIntervalDays = ca.CycleIntervalDays,
                    Milestone = ca.Milestone,
                    Instructions = ca.Instructions,
                    DefaultInventoryItemId = ca.DefaultInventoryItemId,
                    DefaultItemName = ca.DefaultInventoryItem?.ItemName,
                    UnitCode = ca.DefaultInventoryItem?.StockUnit?.Code,
                    UnitName = ca.DefaultInventoryItem?.StockUnit?.Name,
                    DefaultQuantity = ca.DefaultQuantity
                }).ToList()
            }).ToList()
        }).ToList();

        return Result.Success(new VarietyLifecycleDetailDto(() => Convert.ToBase64String(newLifecycle.RowVersion))
        {
            Id = newLifecycle.Id,
            MemberOrchardId = newLifecycle.MemberOrchardId,
            VarietyId = newLifecycle.VarietyId,
            VarietyName = variety?.Name ?? string.Empty,
            FruitTypeName = variety?.FruitTypeName ?? string.Empty,
            Version = newLifecycle.Version,
            EffectiveDate = newLifecycle.EffectiveDate,
            IsCurrent = newLifecycle.IsCurrent,
            Stages = stagesDto
        });
    }
}
