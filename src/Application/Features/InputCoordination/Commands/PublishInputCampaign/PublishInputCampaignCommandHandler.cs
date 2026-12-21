using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.PublishInputCampaign;

internal sealed class PublishInputCampaignCommandHandler(
    IProductUnitResolver resolver,
    IInputCoordinationRepository repository,
    TimeProvider clock,
    InputCoordinationOperationContext operation)
    : IRequestHandler<PublishInputCampaignCommand, Result>
{
    public async Task<Result> Handle(PublishInputCampaignCommand request, CancellationToken ct)
    {
        operation.Begin();
        var campaign = await repository.GetCampaignAsync(request.CampaignId, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(request.CampaignId));
        }

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, campaign, request.Body.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (campaign.Status != InputCampaignStatus.Draft)
        {
            return Result.Failure(InputCampaignErrors.CampaignAlreadyClosed);
        }

        var productIds = campaign.CampaignItems.Select(x => x.InputProductId).Distinct().ToArray();
        var catalog = await resolver.LoadAsync(productIds, ct);
        var result = CampaignUnitRules.Validate(campaign, catalog, clock.GetVietnamToday());
        if (result.IsFailure)
        {
            return result;
        }

        await repository.AddPublicationNotificationsAsync(campaign, clock.GetUtcNow(), ct);
        operation.Published(campaign.Id);
        operation.Coordinate(campaign.Id);
        return Result.Success();
    }
}
