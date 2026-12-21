using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.ChangeInputCampaign;

internal sealed class ChangeInputCampaignCommandHandler(
    IProductUnitResolver resolver,
    IInputCoordinationRepository repository, InputCoordinationOperationContext operation,
    IChangeHistoryRepository history, ICurrentUser currentUser, TimeProvider clock, IClientIpProvider ip)
    : IRequestHandler<ChangeInputCampaignCommand, Result>
{
    public async Task<Result> Handle(ChangeInputCampaignCommand request, CancellationToken ct)
    {
        var campaign = await repository.GetCampaignAsync(request.Id, ct);
        if (campaign is null)
        {
            return Result.Failure(InputCampaignErrors.NotFound(request.Id));
        }

        if (!await InputCoordinationVersion.MatchesSnapshotAsync(repository, campaign, request.ExpectedVersion, ct))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        operation.Begin(request.Reason?.Trim());
        if (request.Change != CampaignChange.DeleteDraft)
        {
            operation.Coordinate(campaign.Id);
        }
        return request.Change switch
        {
            CampaignChange.UpdateDraft => await UpdateDraftAsync(campaign, request.Campaign!, ct),
            CampaignChange.DeleteDraft => await DeleteDraftAsync(campaign, ct),
            CampaignChange.CloseRegistration => campaign.CloseRegistrationEarly(),
            CampaignChange.Cancel => campaign.CancelBeforePurchase(),
            _ => Result.Failure(InputCoordinationErrors.InvalidRequest)
        };
    }

    private async Task<Result> UpdateDraftAsync(InputCampaign campaign, CreateCampaignInput body, CancellationToken ct)
    {
        if (!campaign.IsUnusedDraft)
        {
            return Result.Failure(InputCampaignErrors.CampaignAlreadyClosed);
        }

        var lines = body.Items!;
        var products = await repository.GetProductsAsync(lines.Select(line => line.InputProductId).Distinct().ToArray(), ct);
        var units = await repository.GetUnitsAsync(lines.Select(line => line.UnitId).Distinct().ToArray(), ct);
        var missingProduct = lines.FirstOrDefault(line => products.All(product => product.Id != line.InputProductId));
        if (missingProduct is not null)
        {
            return Result.Failure(InputProductErrors.NotFound(missingProduct.InputProductId));
        }
        var missingUnit = lines.FirstOrDefault(line => units.All(unit => unit.Id != line.UnitId));
        if (missingUnit is not null)
        {
            return Result.Failure(UnitErrors.NotFound(missingUnit.UnitId));
        }
        if (products.Any(product => product.Status != MasterDataStatus.Active) || units.Any(unit => unit.Status != MasterDataStatus.Active))
        {
            return Result.Failure(InputCoordinationErrors.InactiveReference);
        }

        var prepared = InputCampaign.Create(body.CampaignName!, body.Mode, body.SupplierArrangement!,
            body.RegistrationDeadline!.Value, body.DeliveryWindowNote, body.Notes, id: campaign.Id,
            registrationStartDate: body.RegistrationStartDate, expectedDeliveryDate: body.ExpectedDeliveryDate);
        if (prepared.IsFailure)
        {
            return Result.Failure(prepared.Error);
        }

        foreach (var line in lines)
        {
            var staged = prepared.Value.AddItem(line.InputProductId, line.UnitId, line.EstimatedUnitPrice!.Value, line.OfferedQuantity);
            if (staged.IsFailure)
            {
                return Result.Failure(staged.Error);
            }
        }

        var catalog = await resolver.LoadAsync(products.Select(x => x.Id).ToArray(), ct);
        var validation = CampaignUnitRules.Validate(prepared.Value, catalog);
        if (validation.IsFailure)
        {
            return validation;
        }

        var result = campaign.ApplyDraft(prepared.Value);
        if (result.IsSuccess)
        {
            repository.TrackDraftItems(campaign);
        }
        return result;
    }

    private async Task<Result> DeleteDraftAsync(InputCampaign campaign, CancellationToken ct)
    {
        if (!campaign.IsUnusedDraft)
        {
            return Result.Failure(InputCampaignErrors.CampaignAlreadyClosed);
        }

        var before = JsonSerializer.Serialize(new { campaign.CampaignName, campaign.CampaignCode, campaign.Status,
            Items = campaign.CampaignItems.Select(item => item.Id) });
        await history.AddAsync(ChangeHistory.Create(nameof(InputCampaign), campaign.Id, "Delete", null, before, null,
            reason: null, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        repository.RemoveDraft(campaign);
        return Result.Success();
    }
}
