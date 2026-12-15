using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.UpdateInputDemand;

internal sealed class UpdateInputDemandCommandHandler(
    IInputCoordinationRepository repository,
    IMemberOrchardRepository orchards,
    ICurrentUser currentUser,
    TimeProvider clock,
    InputCoordinationOperationContext operation)
    : IRequestHandler<UpdateInputDemandCommand, Result>
{
    public async Task<Result> Handle(UpdateInputDemandCommand request, CancellationToken ct)
    {
        var campaignId = request.CampaignId;
        var id = request.Id;
        var body = request.Body;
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

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, demand, body.ExpectedVersion, ct))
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
        if (result.IsFailure)
        {
            return result;
        }

        operation.Coordinate(campaign.Id);
        return Result.Success();
    }
}
