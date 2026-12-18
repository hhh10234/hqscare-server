using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;

internal sealed class RecordToolStatusChangeCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IInventoryItemRepository itemRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<RecordToolStatusChangeCommand, Result>
{
    public async Task<Result> Handle(RecordToolStatusChangeCommand request, CancellationToken cancellationToken)
    {
        var orchard = await orchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var item = await itemRepository.GetForUpdateAsync(request.ItemId, request.RowVersion, cancellationToken);
        if (item is null || item.MemberOrchardId != orchard.Id)
        {
            return Result.Failure(InventoryItemErrors.NotFound(request.ItemId));
        }

        if (!item.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (item.ItemType != InventoryItemType.ReusableTool)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (item.Status == InventoryItemStatus.Retired)
        {
            return Result.Failure(InventoryItemErrors.ItemRetired);
        }

        var quantity = request.Quantity ?? throw new InvalidOperationException("Quantity is required.");
        var fromStatus = MapStatus(request.FromStatus ?? throw new InvalidOperationException("Source tool status is required."));
        var toStatus = MapStatus(request.ToStatus ?? throw new InvalidOperationException("Destination tool status is required."));

        var preflight = ToolStatusChangeRules.Validate(item, fromStatus, toStatus, quantity);
        if (preflight.IsFailure)
        {
            return preflight;
        }

        var sourceColumn = PoolColumn(fromStatus);
        var destinationColumn = PoolColumn(toStatus);
        var previousSource = PoolValue(item, fromStatus);
        var previousDestination = PoolValue(item, toStatus);

        var now = clock.GetUtcNow();
        var updateResult = item.UpdateToolStatus(fromStatus, toStatus, quantity, now, request.Note);
        if (updateResult.IsFailure)
        {
            return updateResult;
        }

        var movement = item.Movements.Last();

        var oldValues = new Dictionary<string, object?>
        {
            [sourceColumn] = previousSource,
            [destinationColumn] = previousDestination
        };

        var newValues = new Dictionary<string, object?>
        {
            [sourceColumn] = PoolValue(item, fromStatus),
            [destinationColumn] = PoolValue(item, toStatus),
            ["ToolStatusMovementId"] = movement.Id,
            ["FromStatus"] = fromStatus.ToString(),
            ["ToStatus"] = toStatus.ToString(),
            ["Quantity"] = quantity
        };

        var history = ChangeHistory.Create(
            entityType: nameof(InventoryItem),
            entityId: item.Id,
            action: "Update",
            changedFields: $"{sourceColumn},{destinationColumn}",
            oldValues: JsonSerializer.Serialize(oldValues),
            newValues: JsonSerializer.Serialize(newValues),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }

    private static ToolStatus MapStatus(ToolStatusTransitionPool status) => status switch
    {
        ToolStatusTransitionPool.Available => ToolStatus.Available,
        ToolStatusTransitionPool.Damaged => ToolStatus.Damaged,
        ToolStatusTransitionPool.Lost => ToolStatus.Lost,
        ToolStatusTransitionPool.Retired => ToolStatus.Retired,
        _ => throw new InvalidOperationException("Unsupported tool status pool.")
    };

    private static string PoolColumn(ToolStatus status) => status switch
    {
        ToolStatus.Available => nameof(InventoryItem.AvailableQuantity),
        ToolStatus.Damaged => nameof(InventoryItem.DamagedQuantity),
        ToolStatus.Lost => nameof(InventoryItem.LostQuantity),
        ToolStatus.Retired => nameof(InventoryItem.RetiredQuantity),
        _ => throw new InvalidOperationException("Unsupported tool status pool.")
    };

    private static decimal PoolValue(InventoryItem item, ToolStatus status) => status switch
    {
        ToolStatus.Available => item.AvailableQuantity,
        ToolStatus.Damaged => item.DamagedQuantity,
        ToolStatus.Lost => item.LostQuantity,
        ToolStatus.Retired => item.RetiredQuantity,
        _ => throw new InvalidOperationException("Unsupported tool status pool.")
    };
}
