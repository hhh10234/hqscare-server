using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.InputCoordination.Common;

internal static class CampaignUnitRules
{
    internal static Result Validate(InputCampaign campaign,
        IReadOnlyDictionary<Guid, IReadOnlyList<ProductUnitChoice>> catalog, DateOnly? publishOn = null)
    {
        Dictionary<Guid, (Guid StockUnitId, decimal Factor)> snapshots = [];
        foreach (var item in campaign.CampaignItems)
        {
            if (!catalog.TryGetValue(item.InputProductId, out var links))
            {
                return Result.Failure(ProductUnitErrors.InvalidConfiguration);
            }

            var stock = links.FirstOrDefault(x => x.IsStockUnit);
            if (stock is null)
            {
                continue;
            }

            var purchase = links.FirstOrDefault(x => x.Id == item.UnitId && x.IsPurchaseUnit);
            if (purchase?.ConversionFactor is not decimal factor || !item.IsValidConversion(stock.Id, factor))
            {
                return Result.Failure(InputCoordinationErrors.InvalidRequest);
            }

            snapshots.Add(item.Id, (stock.Id, factor));
        }

        return publishOn is DateOnly date ? campaign.Publish(date, snapshots) : Result.Success();
    }
}
