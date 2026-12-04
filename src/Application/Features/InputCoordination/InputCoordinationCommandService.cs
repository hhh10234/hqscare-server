using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.InputCoordination;

internal sealed class InputCoordinationCommandService(
    IInputCoordinationRepository repository, IMemberOrchardRepository orchards,
    ICurrentUser currentUser, TimeProvider clock, InputCoordinationOperationContext operation)
{
    private static bool Matches(byte[] actual, byte[]? expected) => expected is not null && actual.SequenceEqual(expected);
    private async Task<bool> MatchesSnapshotAsync(BaseAuditableEntity entity, byte[]? expected, CancellationToken ct)
    {
        var revision = await repository.GetAuditRevisionAsync(entity.GetType().Name, entity.Id, ct);
        return Matches(InputCoordinationVersion.Create(entity.Id, revision, entity.CreatedAt, entity.ModifiedAt), expected);
    }

    private Result Changed(InputCampaign campaign)
    {
        operation.Coordinate(campaign.Id);
        return Result.Success();
    }

    public async Task<Result<CoordinationResourceDto>> CreateCampaignAsync(CreateCampaignInput body, CancellationToken ct)
    {
        operation.Begin();
        var lines = body.Items!;
        var products = await repository.GetProductsAsync(lines.Select(x => x.InputProductId).Distinct().ToArray(), ct);
        var units = await repository.GetUnitsAsync(lines.Select(x => x.UnitId).Distinct().ToArray(), ct);
        if (products.Count != lines.Select(x => x.InputProductId).Distinct().Count())
        {
            var known = products.Select(x => x.Id).ToHashSet();
            return Result.Failure<CoordinationResourceDto>(InputProductErrors.NotFound(lines.First(x => !known.Contains(x.InputProductId)).InputProductId));
        }
        if (units.Count != lines.Select(x => x.UnitId).Distinct().Count())
        {
            var known = units.Select(x => x.Id).ToHashSet();
            return Result.Failure<CoordinationResourceDto>(UnitErrors.NotFound(lines.First(x => !known.Contains(x.UnitId)).UnitId));
        }

        if (products.Any(x => x.Status != MasterDataStatus.Active) || units.Any(x => x.Status != MasterDataStatus.Active))
        {
            return Result.Failure<CoordinationResourceDto>(InputCoordinationErrors.InactiveReference);
        }

        var created = InputCampaign.Create(body.CampaignName!, body.Mode, body.SupplierArrangement!, body.RegistrationDeadline!.Value,
            body.DeliveryWindowNote, body.Notes, registrationStartDate: body.RegistrationStartDate, expectedDeliveryDate: body.ExpectedDeliveryDate);
        if (created.IsFailure)
        {
            return Result.Failure<CoordinationResourceDto>(created.Error);
        }

        var campaign = created.Value;
        foreach (var line in lines)
        {
            var item = campaign.AddItem(line.InputProductId, line.UnitId, line.EstimatedUnitPrice!.Value, line.OfferedQuantity);
            if (item.IsFailure)
            {
                return Result.Failure<CoordinationResourceDto>(item.Error);
            }
        }
        await repository.AddCampaignAsync(campaign, ct);
        return Result.Success(new CoordinationResourceDto(campaign.Id));
    }

    public async Task<Result> PublishAsync(Guid campaignId, CampaignVersionInput body, CancellationToken ct)
    {
        operation.Begin();
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await MatchesSnapshotAsync(campaign, body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var result = campaign.Publish(clock.GetVietnamToday());
        if (result.IsFailure)
        {
            return result;
        }

        await repository.AddPublicationNotificationsAsync(campaign, clock.GetUtcNow(), ct);
        operation.Published(campaign.Id);
        return Changed(campaign);
    }

    public async Task<Result<CoordinationResourceDto>> RegisterDemandAsync(Guid campaignId, RegisterDemandInput body, CancellationToken ct)
    {
        operation.Begin();
        var orchard = await orchards.GetByIdAsync(body.TargetOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CoordinationResourceDto>(MemberOrchardErrors.NotFound(body.TargetOrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<CoordinationResourceDto>(InputCoordinationErrors.InactiveReference);
        }

        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null || campaign.Status == InputCampaignStatus.Draft)
        {
            return Result.Failure<CoordinationResourceDto>(InputCampaignErrors.NotFound(campaignId));
        }

        var item = campaign.CampaignItems.FirstOrDefault(x => x.Id == body.CampaignItemId);
        if (item is null)
        {
            return Result.Failure<CoordinationResourceDto>(CampaignItemErrors.NotFound(body.CampaignItemId));
        }

        var demand = campaign.InputDemands.FirstOrDefault(x => x.CampaignItemId == item.Id && x.MemberOrchardId == orchard.Id);
        if (demand is not null && demand.RequestedQuantity > 0m)
        {
            return Result.Failure<CoordinationResourceDto>(InputDemandErrors.DemandAlreadySubmitted);
        }

        if (campaign.Mode == InputCampaignMode.QuantityLimitedOffer && (!item.OfferedQuantity.HasValue || item.OfferedQuantity.Value <= 0m))
        {
            return Result.Failure<CoordinationResourceDto>(InputCampaignErrors.InvalidOfferedQuantity);
        }
        if (campaign.Mode == InputCampaignMode.QuantityLimitedOffer &&
            campaign.InputDemands.Where(x => x.RequestedQuantity > 0m && x.CampaignItemId == item.Id).Sum(x => x.RequestedQuantity) + body.RequestedQuantity!.Value > item.OfferedQuantity)
        {
            return Result.Failure<CoordinationResourceDto>(InputCoordinationErrors.RequestExceedsOfferedQuantity);
        }

        if (demand is null)
        {
            var created = InputDemand.Create(campaignId, item.Id, orchard.Id, body.RequestedQuantity!.Value, clock.GetVietnamToday(), campaign);
            if (created.IsFailure)
            {
                return Result.Failure<CoordinationResourceDto>(created.Error);
            }

            demand = created.Value;
            await repository.AddDemandAsync(demand, ct);
        }
        else
        {
            var restored = demand.RestoreDemand(body.RequestedQuantity!.Value, campaign, clock.GetVietnamToday());
            if (restored.IsFailure)
            {
                return Result.Failure<CoordinationResourceDto>(restored.Error);
            }
        }
        operation.Coordinate(campaign.Id);
        return Result.Success(new CoordinationResourceDto(demand.Id));
    }

    public async Task<Result> UpdateDemandAsync(Guid campaignId, Guid id, UpdateDemandInput body, CancellationToken ct)
    {
        operation.Begin(body.Reason);
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(campaignId));
        }

        var demand = campaign.InputDemands.FirstOrDefault(x => x.Id == id && x.RequestedQuantity > 0m);
        if (demand is null)
        {
            return Result.Failure(InputDemandErrors.NotFound(id));
        }

        var orchard = await orchards.GetByIdAsync(demand.MemberOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(InputDemandErrors.NotFound(id));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure(InputCoordinationErrors.InactiveReference);
        }

        if (!await MatchesSnapshotAsync(demand, body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var item = campaign.CampaignItems.Single(x => x.Id == demand.CampaignItemId);
        if (campaign.Mode == InputCampaignMode.QuantityLimitedOffer && (!item.OfferedQuantity.HasValue || item.OfferedQuantity.Value <= 0m))
        {
            return Result.Failure(InputCampaignErrors.InvalidOfferedQuantity);
        }
        if (campaign.Mode == InputCampaignMode.QuantityLimitedOffer &&
            campaign.InputDemands.Where(x => x.RequestedQuantity > 0m && x.Id != id && x.CampaignItemId == item.Id).Sum(x => x.RequestedQuantity) + body.RequestedQuantity!.Value > item.OfferedQuantity)
        {
            return Result.Failure(InputCoordinationErrors.RequestExceedsOfferedQuantity);
        }

        var result = demand.UpdateQuantity(body.RequestedQuantity!.Value, campaign, clock.GetVietnamToday());
        return result.IsFailure ? result : Changed(campaign);
    }

    public async Task<Result> WithdrawDemandAsync(Guid campaignId, Guid id, WithdrawDemandInput body, CancellationToken ct)
    {
        operation.Begin(body.Reason);
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(campaignId));
        }

        var demand = campaign.InputDemands.FirstOrDefault(x => x.Id == id && x.RequestedQuantity > 0m);
        if (demand is null)
        {
            return Result.Failure(InputDemandErrors.NotFound(id));
        }

        var orchard = await orchards.GetByIdAsync(demand.MemberOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(InputDemandErrors.NotFound(id));
        }

        if (!await MatchesSnapshotAsync(demand, body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var result = demand.Withdraw(campaign, clock.GetVietnamToday());
        return result.IsFailure ? result : Changed(campaign);
    }

    public async Task<Result> ConfirmPurchaseAsync(Guid campaignId, ConfirmPurchaseInput body, CancellationToken ct)
    {
        operation.Begin();
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await MatchesSnapshotAsync(campaign, body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (!campaign.CampaignItems.Select(x => x.Id).ToHashSet().SetEquals(body.Items!.Select(x => x.CampaignItemId)))
        {
            return Result.Failure(InputCoordinationErrors.InvalidRequest);
        }

        if (campaign.Status == InputCampaignStatus.Open)
        {
            var closed = campaign.CloseRegistration(clock.GetVietnamToday());
            if (closed.IsFailure)
            {
                return closed;
            }
        }
        if (campaign.Status != InputCampaignStatus.RegistrationClosed)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotReadyForPurchase);
        }

        var purchases = body.Items!.ToDictionary(x => x.CampaignItemId);
        foreach (var item in campaign.CampaignItems)
        {
            var input = purchases[item.Id];
            var result = item.RecordPurchase(input.PurchasedQuantity!.Value, input.UnitPrice!.Value, input.SupplierReference, input.ExpectedDeliveryDate);
            if (result.IsFailure)
            {
                return result;
            }
        }
        var purchased = campaign.ConfirmPurchase(campaign.InputDemands.Where(x => x.RequestedQuantity > 0m).ToArray());
        return purchased.IsFailure ? purchased : Changed(campaign);
    }

    public async Task<Result> SetAllocationsAsync(Guid campaignId, SetAllocationsInput body, CancellationToken ct)
    {
        operation.Begin(body.Reason);
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await MatchesSnapshotAsync(campaign, body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (campaign.Status != InputCampaignStatus.Purchased)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotReadyForPurchase);
        }

        var demands = campaign.InputDemands.Where(x => x.RequestedQuantity > 0m).ToDictionary(x => x.Id);
        var changes = body.Allocations!.ToDictionary(x => x.DemandId, x => x.AllocatedQuantity!.Value);
        if (changes.Keys.Any(id => !demands.ContainsKey(id)))
        {
            return Result.Failure(InputCoordinationErrors.InvalidRequest);
        }

        if (string.IsNullOrWhiteSpace(body.Reason) && changes.Keys.Any(id => demands[id].AllocatedQuantity.HasValue))
        {
            return Result.Failure(ValidationError.FromItems([
                new ValidationErrorItem("reason", InputCoordinationValidationCodes.InputCampaignReasonRequired,
                    "Reason is required when updating an existing allocation.")
            ]));
        }

        foreach (var item in campaign.CampaignItems)
        {
            var finalTotal = demands.Values.Where(x => x.CampaignItemId == item.Id).Sum(x => changes.GetValueOrDefault(x.Id, x.AllocatedQuantity ?? 0m));
            if (finalTotal > item.PurchasedQuantity)
            {
                return Result.Failure(CampaignItemErrors.AllocationExceedsPurchasedQuantity);
            }
        }
        foreach (var (id, quantity) in changes.OrderBy(x => x.Value - (demands[x.Key].AllocatedQuantity ?? 0m)))
        {
            var demand = demands[id];
            var handed = campaign.InputHandovers.Where(x => x.MemberOrchardId == demand.MemberOrchardId)
                .SelectMany(x => x.InputHandoverLines).Where(x => x.CampaignItemId == demand.CampaignItemId).Sum(x => x.HandoverQuantity);
            if (quantity < handed)
            {
                return Result.Failure(InputCoordinationErrors.AllocationBelowHandedOverQuantity);
            }

            var item = campaign.CampaignItems.Single(x => x.Id == demand.CampaignItemId);
            var result = demand.Allocate(quantity, item, demands.Values.Where(x => x.CampaignItemId == item.Id && x.Id != id).ToArray());
            if (result.IsFailure)
            {
                return result;
            }
        }
        return Changed(campaign);
    }

    public async Task<Result<CoordinationResourceDto>> CreateDeliveryAsync(Guid campaignId, CreateSupplierDeliveryInput body, CancellationToken ct)
    {
        operation.Begin();
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure<CoordinationResourceDto>(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await MatchesSnapshotAsync(campaign, body.ExpectedVersion, ct))
        {
            return Result.Failure<CoordinationResourceDto>(CommonErrors.ConcurrencyConflict);
        }

        if (campaign.Status != InputCampaignStatus.Purchased)
        {
            return Result.Failure<CoordinationResourceDto>(InputCampaignErrors.CampaignNotReadyForPurchase);
        }

        var created = SupplierDelivery.Create(campaignId, body.DeliveryReference!, body.DeliveryDate!.Value, body.Note);
        if (created.IsFailure)
        {
            return Result.Failure<CoordinationResourceDto>(created.Error);
        }

        var delivery = created.Value;
        foreach (var input in body.Lines!)
        {
            var item = campaign.CampaignItems.FirstOrDefault(x => x.Id == input.CampaignItemId);
            if (item is null)
            {
                return Result.Failure<CoordinationResourceDto>(CampaignItemErrors.NotFound(input.CampaignItemId));
            }

            var prior = campaign.SupplierDeliveries.SelectMany(x => x.SupplierDeliveryLines)
                .Where(x => x.CampaignItemId == item.Id).Sum(x => x.ReceivedQuantity);
            var result = delivery.AddLine(item.Id, input.ReceivedQuantity!.Value, item, prior, input.Note, body.ConfirmedExcess);
            if (result.IsFailure)
            {
                return Result.Failure<CoordinationResourceDto>(result.Error);
            }
        }
        await repository.AddDeliveryAsync(delivery, ct);
        operation.Coordinate(campaign.Id);
        return Result.Success(new CoordinationResourceDto(delivery.Id));
    }

    public async Task<Result<CoordinationResourceDto>> CreateHandoverAsync(Guid campaignId, CreateHandoverInput body, CancellationToken ct)
    {
        operation.Begin();
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure<CoordinationResourceDto>(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await MatchesSnapshotAsync(campaign, body.ExpectedVersion, ct))
        {
            return Result.Failure<CoordinationResourceDto>(CommonErrors.ConcurrencyConflict);
        }

        if (campaign.Status != InputCampaignStatus.Purchased)
        {
            return Result.Failure<CoordinationResourceDto>(InputCampaignErrors.CampaignNotReadyForPurchase);
        }

        var orchard = await orchards.GetByIdAsync(body.TargetOrchardId, ct);
        if (orchard is null)
        {
            return Result.Failure<CoordinationResourceDto>(MemberOrchardErrors.NotFound(body.TargetOrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<CoordinationResourceDto>(InputCoordinationErrors.InactiveReference);
        }

        var created = InputHandover.Create(campaignId, orchard.Id, body.HandoverCode!, body.HandoverDate!.Value, body.Notes);
        if (created.IsFailure)
        {
            return Result.Failure<CoordinationResourceDto>(created.Error);
        }

        var handover = created.Value;
        foreach (var input in body.Lines!)
        {
            var demand = campaign.InputDemands.FirstOrDefault(x => x.RequestedQuantity > 0m && x.MemberOrchardId == orchard.Id && x.CampaignItemId == input.CampaignItemId);
            if (demand is null || !demand.AllocatedQuantity.HasValue)
            {
                return Result.Failure<CoordinationResourceDto>(InputCoordinationErrors.InvalidRequest);
            }

            var previous = campaign.InputHandovers.Where(x => x.MemberOrchardId == orchard.Id)
                .SelectMany(x => x.InputHandoverLines).Where(x => x.CampaignItemId == input.CampaignItemId).Sum(x => x.HandoverQuantity);
            var received = campaign.SupplierDeliveries.SelectMany(x => x.SupplierDeliveryLines)
                .Where(x => x.CampaignItemId == input.CampaignItemId).Sum(x => x.ReceivedQuantity);
            var handed = campaign.InputHandovers.SelectMany(x => x.InputHandoverLines)
                .Where(x => x.CampaignItemId == input.CampaignItemId).Sum(x => x.HandoverQuantity);
            var added = handover.AddLine(input.CampaignItemId, input.HandoverQuantity!.Value, demand.AllocatedQuantity.Value - previous, received - handed);
            if (added.IsFailure)
            {
                return Result.Failure<CoordinationResourceDto>(added.Error);
            }
        }
        await repository.AddHandoverAsync(handover, ct);
        operation.Coordinate(campaign.Id);
        return Result.Success(new CoordinationResourceDto(handover.Id));
    }

    public async Task<Result> ConfirmHandoverAsync(Guid id, ConfirmHandoverInput body, CancellationToken ct)
    {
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

        if (!await MatchesSnapshotAsync(handover, body.ExpectedVersion, ct))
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

            if (!Matches(stock.RowVersion, input.ExpectedInventoryVersion))
            {
                return Result.Failure(CommonErrors.ConcurrencyConflict);
            }

            var line = handover.InputHandoverLines.Single(x => x.Id == input.HandoverLineId);
            var source = campaign.CampaignItems.Single(x => x.Id == line.CampaignItemId);
            var matchesPackage = source.Unit is not null &&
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
        return Changed(campaign);
    }
}
