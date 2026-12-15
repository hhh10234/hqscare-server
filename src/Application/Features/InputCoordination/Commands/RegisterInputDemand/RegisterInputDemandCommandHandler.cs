using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.RegisterInputDemand;

internal sealed class RegisterInputDemandCommandHandler(
    IInputCoordinationRepository repository,
    IMemberOrchardRepository orchards,
    ICurrentUser currentUser,
    TimeProvider clock,
    InputCoordinationOperationContext operation)
    : IRequestHandler<RegisterInputDemandCommand, Result<CoordinationResourceResponse>>
{
    public async Task<Result<CoordinationResourceResponse>> Handle(RegisterInputDemandCommand request, CancellationToken ct)
    {
        operation.Begin();
        var campaignId = request.CampaignId;
        var body = request.Body;
        var orchard = await orchards.GetByIdAsync(body.TargetOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CoordinationResourceResponse>(MemberOrchardErrors.NotFound(body.TargetOrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<CoordinationResourceResponse>(InputCoordinationErrors.InactiveReference);
        }

        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null || campaign.Status == InputCampaignStatus.Draft)
        {
            return Result.Failure<CoordinationResourceResponse>(InputCampaignErrors.NotFound(campaignId));
        }

        var item = campaign.CampaignItems.FirstOrDefault(x => x.Id == body.CampaignItemId);
        if (item is null)
        {
            return Result.Failure<CoordinationResourceResponse>(CampaignItemErrors.NotFound(body.CampaignItemId));
        }

        var demand = campaign.InputDemands.FirstOrDefault(x => x.CampaignItemId == item.Id && x.MemberOrchardId == orchard.Id);
        if (demand is not null && demand.RequestedQuantity > 0m)
        {
            return Result.Failure<CoordinationResourceResponse>(InputDemandErrors.DemandAlreadySubmitted);
        }

        if (campaign.Mode == InputCampaignMode.QuantityLimitedOffer && (!item.OfferedQuantity.HasValue || item.OfferedQuantity.Value <= 0m))
        {
            return Result.Failure<CoordinationResourceResponse>(InputCampaignErrors.InvalidOfferedQuantity);
        }
        if (campaign.Mode == InputCampaignMode.QuantityLimitedOffer &&
            campaign.InputDemands.Where(x => x.RequestedQuantity > 0m && x.CampaignItemId == item.Id).Sum(x => x.RequestedQuantity) + body.RequestedQuantity!.Value > item.OfferedQuantity)
        {
            return Result.Failure<CoordinationResourceResponse>(InputCoordinationErrors.RequestExceedsOfferedQuantity);
        }

        if (demand is null)
        {
            var created = InputDemand.Create(campaignId, item.Id, orchard.Id, body.RequestedQuantity!.Value, clock.GetVietnamToday(), campaign);
            if (created.IsFailure)
            {
                return Result.Failure<CoordinationResourceResponse>(created.Error);
            }

            demand = created.Value;
            await repository.AddDemandAsync(demand, ct);
        }
        else
        {
            var restored = demand.RestoreDemand(body.RequestedQuantity!.Value, campaign, clock.GetVietnamToday());
            if (restored.IsFailure)
            {
                return Result.Failure<CoordinationResourceResponse>(restored.Error);
            }
        }
        operation.Coordinate(campaign.Id);
        return Result.Success(new CoordinationResourceResponse(demand.Id));
    }
}
