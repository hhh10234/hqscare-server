using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Varieties;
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
    IVarietyQueries varietyQueries,
    IInventoryItemRepository inventoryItemRepository,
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
        var orchard = await memberOrchardRepository.GetByOwnerIdAsync(currentUser.Id, cancellationToken);
        if (orchard is null)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(MemberOrchardErrors.NotFound(currentUser.Id));
        }

        if (orchard.Status == OrchardStatus.Inactive)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(MemberOrchardErrors.OrchardInactive);
        }

        var varietyId = request.VarietyId!.Value;
        var existing = await varietyLifecycleRepository.GetCurrentByOrchardAndVarietyAsync(orchard.Id, varietyId, cancellationToken);
        if (existing is not null)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(VarietyLifecycleErrors.ActiveLifecycleAlreadyExists);
        }

        var variety = await varietyQueries.GetByIdAsync(varietyId, cancellationToken);
        if (variety is null)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(VarietyErrors.NotFound(varietyId));
        }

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
                return Result.Failure<CreateVarietyLifecycleResponseDto>(InventoryItemErrors.NotFound(itemId));
            }

            inventoryItemMap[itemId] = item;
        }

        var lifecycleResult = VarietyLifecycle.Create(
            orchard.Id,
            varietyId,
            request.EffectiveDate!.Value,
            version: 1);

        if (lifecycleResult.IsFailure)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(lifecycleResult.Error);
        }

        var lifecycle = lifecycleResult.Value;

        foreach (var stageInput in request.Stages!.OrderBy(s => s.StageOrder))
        {
            var stageResult = lifecycle.AddLifecycleStage(
                stageInput.StageOrder!.Value,
                stageInput.StageName!,
                stageInput.TechnicalGuidance);

            if (stageResult.IsFailure)
            {
                return Result.Failure<CreateVarietyLifecycleResponseDto>(stageResult.Error);
            }

            var stageEntity = stageResult.Value;

            foreach (var seasonalInput in (stageInput.SeasonalStages ?? []).OrderBy(ss => ss.StageOrder))
            {
                var seasonalResult = stageEntity.AddSeasonalStage(
                    seasonalInput.StageOrder!.Value,
                    seasonalInput.StageName!);

                if (seasonalResult.IsFailure)
                {
                    return Result.Failure<CreateVarietyLifecycleResponseDto>(seasonalResult.Error);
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
                        return Result.Failure<CreateVarietyLifecycleResponseDto>(actionResult.Error);
                    }
                }
            }
        }

        var validateResult = lifecycle.Validate();
        if (validateResult.IsFailure)
        {
            return Result.Failure<CreateVarietyLifecycleResponseDto>(validateResult.Error);
        }

        await varietyLifecycleRepository.AddAsync(lifecycle, cancellationToken);

        var newValues = JsonSerializer.Serialize(new
        {
            version = lifecycle.Version,
            effectiveDate = lifecycle.EffectiveDate
        });

        var history = ChangeHistory.Create(
            entityType: "VarietyLifecycle",
            entityId: lifecycle.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CreateVarietyLifecycleResponseDto(() => Convert.ToBase64String(lifecycle.RowVersion))
        {
            Id = lifecycle.Id,
            VarietyId = lifecycle.VarietyId,
            Version = lifecycle.Version,
            EffectiveDate = lifecycle.EffectiveDate,
            IsCurrent = lifecycle.IsCurrent
        });
    }
}
