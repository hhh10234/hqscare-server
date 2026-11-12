using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;

internal sealed class CancelCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<CancelCareTaskCommand, Result<CancelCareTaskResponseDto>>
{
    public async Task<Result<CancelCareTaskResponseDto>> Handle(
        CancelCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<CancelCareTaskResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var task = await careTaskRepository.GetWithDetailsByIdAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<CancelCareTaskResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CancelCareTaskResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<CancelCareTaskResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var now = timeProvider.GetUtcNow();
        var reservedItemIds = task.Resources
            .Where(r => r.ReservedQuantity > 0m)
            .Select(r => r.InventoryItemId)
            .Distinct()
            .ToList();

        var itemsToRelease = new List<InventoryItem>();
        if (reservedItemIds.Count > 0)
        {
            var loadedItems = await inventoryItemRepository.GetByIdsAsync(reservedItemIds, cancellationToken);
            var itemMap = loadedItems.ToDictionary(i => i.Id);
            foreach (var r in task.Resources.Where(r => r.ReservedQuantity > 0m))
            {
                var item = r.InventoryItem ?? itemMap.GetValueOrDefault(r.InventoryItemId);
                if (item is not null && !itemsToRelease.Contains(item))
                {
                    itemsToRelease.Add(item);
                }
            }
        }

        var cancelResult = task.Cancel(request.CancellationReason, now, itemsToRelease);
        if (cancelResult.IsFailure)
        {
            return Result.Failure<CancelCareTaskResponseDto>(cancelResult.Error);
        }

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "Status,CancellationReason",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new { Status = task.Status.ToString(), CancellationReason = task.CancellationReason }),
            reason: request.CancellationReason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CancelCareTaskResponseDto(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Status = task.Status,
            CancellationReason = task.CancellationReason!
        });
    }
}
