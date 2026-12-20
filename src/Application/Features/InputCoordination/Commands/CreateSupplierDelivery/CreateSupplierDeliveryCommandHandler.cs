using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateSupplierDelivery;

internal sealed class CreateSupplierDeliveryCommandHandler(
    IInputCoordinationRepository repository,
    InputCoordinationOperationContext operation)
    : IRequestHandler<CreateSupplierDeliveryCommand, Result<CoordinationResourceResponse>>
{
    public async Task<Result<CoordinationResourceResponse>> Handle(CreateSupplierDeliveryCommand request, CancellationToken ct)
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

        var created = SupplierDelivery.Create(campaignId, body.DeliveryReference!, body.DeliveryDate!.Value, body.Note);
        if (created.IsFailure)
        {
            return Result.Failure<CoordinationResourceResponse>(created.Error);
        }

        var delivery = created.Value;
        foreach (var input in body.Lines!)
        {
            var item = campaign.CampaignItems.FirstOrDefault(x => x.Id == input.CampaignItemId);
            if (item is null)
            {
                return Result.Failure<CoordinationResourceResponse>(CampaignItemErrors.NotFound(input.CampaignItemId));
            }

            var prior = campaign.SupplierDeliveries.SelectMany(x => x.SupplierDeliveryLines)
                .Where(x => x.CampaignItemId == item.Id).Sum(x => x.ReceivedQuantity);
            var result = delivery.AddLine(item.Id, input.ReceivedQuantity!.Value, item, prior, input.Note, body.ConfirmedExcess);
            if (result.IsFailure)
            {
                return Result.Failure<CoordinationResourceResponse>(result.Error);
            }
        }
        await repository.AddDeliveryAsync(delivery, ct);
        operation.Coordinate(campaign.Id);
        return Result.Success(new CoordinationResourceResponse(delivery.Id));
    }
}
