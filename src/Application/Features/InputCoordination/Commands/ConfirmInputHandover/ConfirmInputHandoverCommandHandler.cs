using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputHandover;

internal sealed class ConfirmInputHandoverCommandHandler(
    IInputCoordinationRepository repository,
    IMemberOrchardRepository orchards,
    ICurrentUser currentUser,
    TimeProvider clock,
    InputCoordinationOperationContext operation)
    : IRequestHandler<ConfirmInputHandoverCommand, Result>
{
    public async Task<Result> Handle(ConfirmInputHandoverCommand request, CancellationToken ct)
    {
        var id = request.Id;
        var body = request.Body;
        operation.Begin();
        var handover = await repository.GetHandoverAsync(id, ct);
        if (handover is null)
        {
            return Result.Failure(InputHandoverErrors.NotFound(id));
        }

        var orchard = await orchards.GetByIdAsync(handover.MemberOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(InputHandoverErrors.NotFound(id));
        }

        if (handover.Status == HandoverStatus.Confirmed)
        {
            return Result.Failure(InputCoordinationErrors.AlreadyConfirmed);
        }

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, handover, body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var inputs = body.Lines!.ToDictionary(x => x.HandoverLineId);
        if (!handover.InputHandoverLines.Select(x => x.Id).ToHashSet().SetEquals(inputs.Keys))
        {
            return Result.Failure(InputCoordinationErrors.InvalidRequest);
        }

        var campaign = await repository.GetCampaignAsync(handover.InputCampaignId, ct);
        if (campaign is null || campaign.Status != InputCampaignStatus.Purchased)
        {
            return Result.Failure(InputCoordinationErrors.InvalidRequest);
        }

        var items = (await repository.GetInventoryItemsAsync(body.Lines!.Where(x => x.ReceivedQuantity > 0)
            .Select(x => x.InventoryItemId!.Value).Distinct().Order().ToArray(), ct)).ToDictionary(x => x.Id);
        foreach (var input in body.Lines!.Where(x => x.ReceivedQuantity > 0))
        {
            var itemId = input.InventoryItemId!.Value;
            if (!items.TryGetValue(itemId, out var stock) || stock.MemberOrchardId != orchard.Id)
            {
                return Result.Failure(InventoryItemErrors.NotFound(itemId));
            }

            if (!InputCoordinationVersion.Matches(stock.RowVersion, input.ExpectedInventoryVersion))
            {
                return Result.Failure(CommonErrors.ConcurrencyConflict);
            }

            var line = handover.InputHandoverLines.Single(x => x.Id == input.HandoverLineId);
            var source = campaign.CampaignItems.Single(x => x.Id == line.CampaignItemId);
            var matchesPackage = stock.PurchasePackageUnitId is { } packageUnitId
                ? packageUnitId == source.UnitId
                : source.Unit is not null &&
                    (string.Equals(stock.PurchasePackage, source.Unit.Code, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(stock.PurchasePackage, source.Unit.Name, StringComparison.OrdinalIgnoreCase));
            if (stock.ItemType != InventoryItemType.ConsumableMaterial || stock.Status != InventoryItemStatus.Active ||
                (stock.StockUnitId != source.UnitId && !matchesPackage) ||
                (stock.InputProductId.HasValue && stock.InputProductId != source.InputProductId))
            {
                return Result.Failure(InputCoordinationErrors.IncompatibleInventoryItem);
            }
        }
        var confirmed = handover.Confirm(currentUser.Id, clock.GetUtcNow(), inputs.ToDictionary(x => x.Key,
            x => (x.Value.ReceivedQuantity!.Value, x.Value.DiscrepancyReason)));
        if (confirmed.IsFailure)
        {
            return confirmed;
        }

        foreach (var line in handover.InputHandoverLines.Where(x => x.ReceivedQuantity > 0))
        {
            var input = inputs[line.Id];
            var source = campaign.CampaignItems.Single(x => x.Id == line.CampaignItemId);
            var stock = items[input.InventoryItemId!.Value];
            var received = stock.RecordCooperativeReceipt(line.ReceivedQuantity!.Value, source.UnitPrice!.Value, clock.GetUtcNow(), line.Id,
                stock.StockUnitId == source.UnitId ? null : stock.ConversionFactor);
            if (received.IsFailure)
            {
                return received;
            }

        }

        operation.Coordinate(campaign.Id);
        return Result.Success();
    }
}
