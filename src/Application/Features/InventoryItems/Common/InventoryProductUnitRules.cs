using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.InventoryItems.Common;

internal static class InventoryProductUnitRules
{
    internal static async Task<Result> CheckAsync(IProductUnitResolver resolver, Guid? productId,
        Guid stockUnitId, Guid? packageUnitId, decimal factor, bool receipt, CancellationToken ct)
    {
        if (productId is not Guid id)
        {
            return Result.Success();
        }

        var catalog = await resolver.LoadAsync([id], ct);
        return catalog.TryGetValue(id, out var links) && Matches(links, stockUnitId, packageUnitId, factor, receipt)
            ? Result.Success()
            : Result.Failure(ProductUnitErrors.InvalidConfiguration);
    }

    internal static bool Matches(IReadOnlyList<ProductUnitChoice> links, Guid stockUnitId,
        Guid? packageUnitId, decimal factor, bool receipt = true)
    {
        var stock = links.FirstOrDefault(x => x.IsStockUnit);
        if (stock is null)
        {
            return true;
        }

        if (stock.Id != stockUnitId)
        {
            return false;
        }

        // A stock-only definition is valid even before the first purchase unit is linked.
        if (packageUnitId is null)
        {
            return !receipt && factor == 1m;
        }

        return links.Any(x => x.Id == packageUnitId && x.IsPurchaseUnit && x.ConversionFactor == factor);
    }
}
