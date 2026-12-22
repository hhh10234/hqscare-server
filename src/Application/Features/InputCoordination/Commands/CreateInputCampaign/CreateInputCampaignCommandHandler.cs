using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;

internal sealed class CreateInputCampaignCommandHandler(
    IProductUnitResolver resolver,
    IInputCoordinationRepository repository,
    InputCoordinationOperationContext operation)
    : IRequestHandler<CreateInputCampaignCommand, Result<CoordinationResourceResponse>>
{
    public async Task<Result<CoordinationResourceResponse>> Handle(CreateInputCampaignCommand request, CancellationToken ct)
    {
        operation.Begin();
        var body = request.Body;
        var lines = body.Items!;
        var products = await repository.GetProductsAsync(lines.Select(x => x.InputProductId).Distinct().ToArray(), ct);
        var units = await repository.GetUnitsAsync(lines.Select(x => x.UnitId).Distinct().ToArray(), ct);
        if (products.Count != lines.Select(x => x.InputProductId).Distinct().Count())
        {
            var known = products.Select(x => x.Id).ToHashSet();
            return Result.Failure<CoordinationResourceResponse>(InputProductErrors.NotFound(lines.First(x => !known.Contains(x.InputProductId)).InputProductId));
        }
        if (units.Count != lines.Select(x => x.UnitId).Distinct().Count())
        {
            var known = units.Select(x => x.Id).ToHashSet();
            return Result.Failure<CoordinationResourceResponse>(UnitErrors.NotFound(lines.First(x => !known.Contains(x.UnitId)).UnitId));
        }

        if (products.Any(x => x.Status != MasterDataStatus.Active) || units.Any(x => x.Status != MasterDataStatus.Active))
        {
            return Result.Failure<CoordinationResourceResponse>(InputCoordinationErrors.InactiveReference);
        }

        var created = InputCampaign.Create(body.CampaignName!, body.Mode, body.SupplierArrangement!, body.RegistrationDeadline!.Value,
            body.DeliveryWindowNote, body.Notes, registrationStartDate: body.RegistrationStartDate, expectedDeliveryDate: body.ExpectedDeliveryDate);
        if (created.IsFailure)
        {
            return Result.Failure<CoordinationResourceResponse>(created.Error);
        }

        var campaign = created.Value;
        foreach (var line in lines)
        {
            var item = campaign.AddItem(line.InputProductId, line.UnitId, line.EstimatedUnitPrice!.Value, line.OfferedQuantity);
            if (item.IsFailure)
            {
                return Result.Failure<CoordinationResourceResponse>(item.Error);
            }
        }
        var catalog = await resolver.LoadAsync(products.Select(x => x.Id).ToArray(), ct);
        var validation = CampaignUnitRules.Validate(campaign, catalog);
        if (validation.IsFailure)
        {
            return Result.Failure<CoordinationResourceResponse>(validation.Error);
        }

        await repository.AddCampaignAsync(campaign, ct);
        return Result.Success(new CoordinationResourceResponse(campaign.Id));
    }
}
