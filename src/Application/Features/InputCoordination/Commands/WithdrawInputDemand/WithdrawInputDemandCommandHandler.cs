using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.WithdrawInputDemand;

internal sealed class WithdrawInputDemandCommandHandler(
    IInputCoordinationRepository repository,
    IMemberOrchardRepository orchards,
    ICurrentUser currentUser,
    TimeProvider clock,
    InputCoordinationOperationContext operation)
    : IRequestHandler<WithdrawInputDemandCommand, Result>
{
    public async Task<Result> Handle(WithdrawInputDemandCommand request, CancellationToken ct)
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

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, demand, body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var result = demand.Withdraw(campaign, clock.GetVietnamToday());
        if (result.IsFailure)
        {
            return result;
        }

        operation.Coordinate(campaign.Id);
        return Result.Success();
    }
}
