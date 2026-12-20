using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.SetInputAllocations;

internal sealed class SetInputAllocationsCommandHandler(
    IInputCoordinationRepository repository,
    InputCoordinationOperationContext operation)
    : IRequestHandler<SetInputAllocationsCommand, Result>
{
    public async Task<Result> Handle(SetInputAllocationsCommand request, CancellationToken ct)
    {
        var campaignId = request.CampaignId;
        var body = request.Body;
        operation.Begin(body.Reason);
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, campaign, body.ExpectedVersion, ct))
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

        var demandsByItem = demands.Values.ToLookup(demand => demand.CampaignItemId);
        foreach (var item in campaign.CampaignItems)
        {
            var finalTotal = demandsByItem[item.Id].Sum(x => changes.GetValueOrDefault(x.Id, x.AllocatedQuantity ?? 0m));
            if (finalTotal > item.PurchasedQuantity)
            {
                return Result.Failure(CampaignItemErrors.AllocationExceedsPurchasedQuantity);
            }
        }

        // Index the lines on first use. Sum only the group being checked in this step.
        ILookup<(Guid OrchardId, Guid ItemId), InputHandoverLine>? handoverLinesByOrchardAndItem = null;
        foreach (var (id, quantity) in changes.OrderBy(x => x.Value - (demands[x.Key].AllocatedQuantity ?? 0m)))
        {
            var demand = demands[id];
            handoverLinesByOrchardAndItem ??= campaign.InputHandovers
                .SelectMany(handover => handover.InputHandoverLines,
                    (handover, line) => (handover.MemberOrchardId, Line: line))
                .ToLookup(entry => (entry.MemberOrchardId, entry.Line.CampaignItemId), entry => entry.Line);
            var handed = handoverLinesByOrchardAndItem[(demand.MemberOrchardId, demand.CampaignItemId)]
                .Sum(line => line.HandoverQuantity);
            if (quantity < handed)
            {
                return Result.Failure(InputCoordinationErrors.AllocationBelowHandedOverQuantity);
            }

            var item = campaign.CampaignItems.Single(x => x.Id == demand.CampaignItemId);
            var result = demand.Allocate(quantity, item, demandsByItem[item.Id].Where(x => x.Id != id).ToArray());
            if (result.IsFailure)
            {
                return result;
            }
        }

        operation.Coordinate(campaign.Id);
        return Result.Success();
    }
}
