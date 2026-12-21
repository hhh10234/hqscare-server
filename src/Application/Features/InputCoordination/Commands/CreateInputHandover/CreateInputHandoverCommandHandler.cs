using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputHandover;

internal sealed class CreateInputHandoverCommandHandler(
    IInputCoordinationRepository repository,
    IMemberOrchardRepository orchards,
    InputCoordinationOperationContext operation)
    : IRequestHandler<CreateInputHandoverCommand, Result<CoordinationResourceResponse>>
{
    public async Task<Result<CoordinationResourceResponse>> Handle(CreateInputHandoverCommand request, CancellationToken ct)
    {
        var campaignId = request.CampaignId;
        var body = request.Body;
        operation.Begin();
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure<CoordinationResourceResponse>(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, campaign, body.ExpectedVersion, ct))
        {
            return Result.Failure<CoordinationResourceResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (campaign.Status != InputCampaignStatus.Purchased)
        {
            return Result.Failure<CoordinationResourceResponse>(InputCampaignErrors.CampaignNotReadyForPurchase);
        }

        var orchard = await orchards.GetByIdAsync(body.TargetOrchardId, ct);
        if (orchard is null)
        {
            return Result.Failure<CoordinationResourceResponse>(MemberOrchardErrors.NotFound(body.TargetOrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<CoordinationResourceResponse>(InputCoordinationErrors.InactiveReference);
        }

        var created = InputHandover.Create(campaignId, orchard.Id, body.HandoverCode!, body.HandoverDate!.Value, body.Notes);
        if (created.IsFailure)
        {
            return Result.Failure<CoordinationResourceResponse>(created.Error);
        }

        var handover = created.Value;
        foreach (var input in body.Lines!)
        {
            var demand = campaign.InputDemands.FirstOrDefault(x => x.RequestedQuantity > 0m && x.MemberOrchardId == orchard.Id && x.CampaignItemId == input.CampaignItemId);
            var source = campaign.CampaignItems.FirstOrDefault(x => x.Id == input.CampaignItemId);
            if (demand is null || !demand.AllocatedQuantity.HasValue || source is null || !source.HasValidUnitsForHandover())
            {
                return Result.Failure<CoordinationResourceResponse>(InputCoordinationErrors.InvalidRequest);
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
                return Result.Failure<CoordinationResourceResponse>(added.Error);
            }
        }
        await repository.AddHandoverAsync(handover, ct);
        operation.Coordinate(campaign.Id);
        return Result.Success(new CoordinationResourceResponse(handover.Id));
    }
}
