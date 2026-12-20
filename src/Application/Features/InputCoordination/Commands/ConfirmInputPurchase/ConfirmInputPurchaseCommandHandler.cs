using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputPurchase;

internal sealed class ConfirmInputPurchaseCommandHandler(
    IInputCoordinationRepository repository,
    TimeProvider clock,
    InputCoordinationOperationContext operation)
    : IRequestHandler<ConfirmInputPurchaseCommand, Result>
{
    public async Task<Result> Handle(ConfirmInputPurchaseCommand request, CancellationToken ct)
    {
        var campaignId = request.CampaignId;
        var body = request.Body;
        operation.Begin();
        var campaign = await repository.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(campaignId));
        }

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, campaign, body.ExpectedVersion, ct))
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
        if (purchased.IsFailure)
        {
            return purchased;
        }

        operation.Coordinate(campaign.Id);
        return Result.Success();
    }
}
