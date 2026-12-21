using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Findings.Commands.CreateCorrectiveCareTask;

internal sealed class CreateCorrectiveCareTaskCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IFindingRepository findingRepository,
    ICareTaskRepository careTaskRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<CreateCorrectiveCareTaskCommand, Result<CareTaskCreatedResponse>>
{
    public async Task<Result<CareTaskCreatedResponse>> Handle(
        CreateCorrectiveCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CareTaskCreatedResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var finding = await findingRepository.GetByIdAsync(request.FindingId, cancellationToken);
        if (finding is null || finding.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<CareTaskCreatedResponse>(FindingErrors.NotFound(request.FindingId));
        }

        // SPEC §10.4: stale OCC token check strictly precedes terminal Resolved check.
        if (!RowVersionHelper.TryParse(request.FindingRowVersion, out var expectedRowVersion) ||
            !finding.RowVersion.SequenceEqual(expectedRowVersion))
        {
            return Result.Failure<CareTaskCreatedResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (finding.Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure<CareTaskCreatedResponse>(finding.GetReadOnlyError());
        }

        var requestedResources = request.PlannedResources ?? [];
        var resolvedInventoryItems = new List<(InventoryItem Item, decimal Quantity)>();

        if (requestedResources.Count > 0)
        {
            var distinctIds = requestedResources
                .Where(r => r?.InventoryItemId is { } id && id != Guid.Empty)
                .Select(r => r!.InventoryItemId!.Value)
                .Distinct()
                .ToList();

            var loadedItems = await inventoryItemRepository.GetByIdsAsync(distinctIds, cancellationToken);
            var itemMap = loadedItems.ToDictionary(i => i.Id);

            foreach (var resource in requestedResources)
            {
                if (resource?.InventoryItemId is not { } itemId || resource.PlannedQuantity is not { } plannedQuantity)
                {
                    return Result.Failure<CareTaskCreatedResponse>(CareTaskErrors.InvalidPlannedQuantity);
                }

                if (!itemMap.TryGetValue(itemId, out var inventoryItem) || inventoryItem.MemberOrchardId != orchard.Id)
                {
                    return Result.Failure<CareTaskCreatedResponse>(InventoryItemErrors.NotFound(itemId));
                }

                if (inventoryItem.ItemType == InventoryItemType.ReusableTool && decimal.Truncate(plannedQuantity) != plannedQuantity)
                {
                    return Result.Failure<CareTaskCreatedResponse>(CareTaskErrors.InvalidResourceQuantity);
                }

                resolvedInventoryItems.Add((inventoryItem, plannedQuantity));
            }
        }

        var inheritedTargetScope = finding.AffectedScope switch
        {
            InspectionScope.Zone => CareTaskTargetScope.Zone,
            InspectionScope.Row => CareTaskTargetScope.Row,
            InspectionScope.Plant => CareTaskTargetScope.Plant,
            _ => CareTaskTargetScope.Zone
        };

        var normalizedTreatment = request.ChosenTreatment!.Trim();
        var normalizedInstructions = string.IsNullOrWhiteSpace(request.WorkInstructions)
            ? null
            : request.WorkInstructions.Trim();
        var normalizedNotes = string.IsNullOrWhiteSpace(request.Notes)
            ? null
            : request.Notes.Trim();

        var taskResult = CareTask.CreateCorrective(
            orchard.Id,
            finding.Id,
            normalizedTreatment,
            inheritedTargetScope,
            request.ExecutionDate!.Value,
            CareTaskExecutionMethod.Personal,
            finding: finding,
            targetZoneId: finding.AffectedZoneId,
            targetZone: finding.AffectedZone,
            targetRowId: finding.AffectedRowId,
            targetRow: finding.AffectedRow,
            targetRowZone: finding.AffectedRow?.Zone,
            targetPlantId: finding.AffectedPlantId,
            targetPlant: finding.AffectedPlant,
            workInstructions: normalizedInstructions,
            notes: normalizedNotes);

        if (taskResult.IsFailure)
        {
            return Result.Failure<CareTaskCreatedResponse>(taskResult.Error);
        }

        var task = taskResult.Value;
        var shortageWarnings = new List<CorrectiveResourceShortageWarningResponse>();

        foreach (var (inventoryItem, quantity) in resolvedInventoryItems)
        {
            var reserveResult = task.AddPlannedResource(inventoryItem, quantity, utcNow);
            if (reserveResult.IsFailure)
            {
                return Result.Failure<CareTaskCreatedResponse>(reserveResult.Error);
            }

            if (reserveResult.Value.ShortageWarning is { } warning)
            {
                shortageWarnings.Add(new CorrectiveResourceShortageWarningResponse
                {
                    InventoryItemId = warning.InventoryItemId,
                    ShortageQuantity = warning.ShortageQuantity
                });
            }
        }

        findingRepository.TouchRowVersion(finding, expectedRowVersion);
        await careTaskRepository.AddAsync(task, cancellationToken);

        var history = ChangeHistory.Create(
            "CareTask",
            task.Id,
            "Create",
            null,
            null,
            JsonSerializer.Serialize(new
            {
                task.FindingId,
                task.ExecutionDate,
                task.ChosenTreatment,
                TargetScope = task.TargetScope.ToString(),
                Status = task.Status.ToString()
            }),
            null,
            currentUser.Id,
            ActorType.User,
            utcNow,
            clientIpProvider.ClientIp);
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CareTaskCreatedResponse(
            () => RowVersionHelper.ToBase64(task.RowVersion),
            () => RowVersionHelper.ToBase64(finding.RowVersion))
        {
            Id = task.Id,
            TaskType = task.TaskType,
            Status = task.Status,
            TargetScope = inheritedTargetScope,
            TargetZoneId = task.TargetZoneId,
            TargetRowId = task.TargetRowId,
            TargetPlantId = task.TargetPlantId,
            ExecutionDate = request.ExecutionDate.Value,
            FindingId = task.FindingId,
            ChosenTreatment = normalizedTreatment,
            WorkInstructions = normalizedInstructions,
            Notes = task.Notes,
            ShortageWarnings = shortageWarnings
        });
    }
}
