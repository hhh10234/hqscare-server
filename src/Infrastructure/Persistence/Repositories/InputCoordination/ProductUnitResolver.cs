using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ProductUnitResolver(ApplicationDbContext context, ProductUnitTransaction transaction)
    : IProductUnitResolver
{
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ProductUnitChoice>>> LoadAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().Order().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ProductUnitChoice>>();
        }

        await transaction.BeginAsync(ct);
        await transaction.LockAsync(ids, false, ct);
        var rows = await context.Set<InputProductUnit>().AsNoTracking()
            .Where(x => ids.Contains(x.InputProductId))
            .OrderBy(x => x.InputProductId).ThenBy(x => x.UnitId)
            .Select(x => new
            {
                x.InputProductId,
                Choice = new ProductUnitChoice(x.UnitId, x.IsStockUnit, x.IsPurchaseUnit,
                    x.ConversionFactor, x.IsDefaultPurchase)
            }).ToListAsync(ct);
        var lookup = rows.ToLookup(x => x.InputProductId, x => x.Choice);
        return ids.ToDictionary(id => id, id => (IReadOnlyList<ProductUnitChoice>)lookup[id].ToArray());
    }
}
