using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.SupplyRequests.Validation;

// GBR-163: a requested quantity takes as many decimals as the unit of its contract item allows.
internal static class SupplyRequestQuantityRule
{
    public static async Task<Error?> CheckAsync(IReadOnlyList<(Guid ContractItemId, decimal? Quantity)> items, ISupplyRequestQueries queries, CancellationToken ct)
    {
        var catalog = await queries.GetItemCatalogAsync(items.Select(i => i.ContractItemId).Distinct().ToArray(), ct);
        var invalid = items.Select((item, index) => (item, index))
            .Where(x => x.item.Quantity is { } quantity && !SupplyQuantity.HasValidScale(quantity, catalog[x.item.ContractItemId].UnitCode))
            .Select(x => new ValidationErrorItem($"items[{x.index}].quantityNeeded", SupplyRequestValidationCodes.ItemsInvalidValue,
                "Use at most two decimals for kg and quintal, three for tonne.")).ToArray();
        return invalid.Length == 0 ? null : ValidationError.FromItems(invalid);
    }
}
