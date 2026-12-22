using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItemStatus;

internal sealed class UpdateInventoryItemStatusCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IInventoryItemRepository itemRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<UpdateInventoryItemStatusCommand, Result>
{
    public async Task<Result> Handle(UpdateInventoryItemStatusCommand request, CancellationToken cancellationToken)
    {
        var active = request.IsActive ?? throw new InvalidOperationException("Active status is required.");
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

        var previous = item.Status;
        // Bringing a retired item back must not create a second active item with the same name (SPEC §22.6).
        if (active && item.Status == InventoryItemStatus.Retired)
        {
            var nameCheck = await InventoryItemReferenceRules.CheckDuplicateNameAsync(
                itemRepository, orchard.Id, item.ItemName, item.Id, cancellationToken);
            if (nameCheck.IsFailure)
            {
                return nameCheck;
            }
        }

        // Retiring keeps every movement and history record of the item (GBR-13).
        var transition = active ? item.Reactivate() : item.Retire();
        if (transition.IsFailure)
        {
            return transition;
        }

        var history = ChangeHistory.Create(
            entityType: nameof(InventoryItem), entityId: item.Id, action: "StatusChange",
            changedFields: nameof(InventoryItem.Status),
            oldValues: JsonSerializer.Serialize(new { Status = previous.ToString() }),
            newValues: JsonSerializer.Serialize(new { Status = item.Status.ToString() }),
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow());
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
