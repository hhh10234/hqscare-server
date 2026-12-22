using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputProductUnitRepository(ApplicationDbContext context, ProductUnitTransaction transaction)
    : IInputProductUnitRepository
{
    private DbSet<InputProductUnit> Links => context.Set<InputProductUnit>();

    public async Task<Result> LockRootAsync(Guid id, bool byProduct, IReadOnlyCollection<Guid> proposedIds, CancellationToken ct)
    {
        await transaction.BeginAsync(ct);
        // Discover removed products as well. A concurrent edge change also bumps the unit token,
        // so checking it under the row lock below invalidates a stale discovery.
        Guid[] productIds = byProduct ? [id] : await Links.AsNoTracking()
            .Where(x => x.UnitId == id).Select(x => x.InputProductId).ToArrayAsync(ct);
        await transaction.LockAsync(byProduct ? productIds : productIds.Union(proposedIds).ToArray(), true, ct);
        // The command has already added the root or installed the client's original token.
        BaseEntity? root = byProduct ? context.InputProducts.Local.FindEntry(id)?.Entity
            : context.Units.Local.FindEntry(id)?.Entity;
        if (root is null)
        {
            return Result.Failure(byProduct ? InputProductErrors.NotFound(id) : UnitErrors.NotFound(id));
        }

        var entry = context.Entry((object)root);
        if (entry.State == EntityState.Added)
        {
            return Result.Success();
        }

        var expected = (byte[])entry.Property(nameof(Unit.RowVersion)).OriginalValue!;
        var persisted = byProduct
            ? await context.Database.SqlQuery<byte[]>($"SELECT [RowVersion] AS [Value] FROM [InputProducts] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}").SingleOrDefaultAsync(ct)
            : await context.Database.SqlQuery<byte[]>($"SELECT [RowVersion] AS [Value] FROM [Units] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}").SingleOrDefaultAsync(ct);
        return persisted is not null && persisted.AsSpan().SequenceEqual(expected)
            ? Result.Success()
            : Result.Failure(CommonErrors.ConcurrencyConflict);
    }

    public Task<bool> HasLinksAsync(Guid id, bool byProduct, CancellationToken ct) =>
        byProduct ? Links.AsNoTracking().AnyAsync(x => x.InputProductId == id, ct)
            : Links.AsNoTracking().AnyAsync(x => x.UnitId == id, ct);

    public async Task<IReadOnlyList<InputProductUnit>> LoadAffectedAsync(
        IReadOnlyCollection<Guid> productIds, Guid? unitId, CancellationToken ct)
    {
        var ids = productIds.ToArray();
        var links = Links.AsNoTracking();
        return await links.Where(x => ids.Contains(x.InputProductId)
                || (unitId.HasValue && links.Any(y => y.UnitId == unitId && y.InputProductId == x.InputProductId)))
            .OrderBy(x => x.InputProductId).ThenBy(x => x.UnitId).ToListAsync(ct);
    }

    public async Task<Result> CheckPartnersAsync(Guid id, IReadOnlyCollection<Guid> ids, bool byProduct, CancellationToken ct)
    {
        var keys = ids.ToArray();
        if (byProduct)
        {
            var units = await context.Units.Where(x => keys.Contains(x.Id)).OrderBy(x => x.Id).ToDictionaryAsync(x => x.Id, ct);
            foreach (var key in keys)
            {
                if (!units.ContainsKey(key))
                {
                    return Result.Failure(UnitErrors.NotFound(key));
                }
            }

            if (context.InputProducts.Local.FindEntry(id)!.Entity.Status != MasterDataStatus.Active
                || units.Values.Any(x => x.Status != MasterDataStatus.Active))
            {
                return Result.Failure(ProductUnitErrors.Inactive);
            }
        }
        else
        {
            var products = await context.InputProducts.Where(x => keys.Contains(x.Id)).OrderBy(x => x.Id).ToDictionaryAsync(x => x.Id, ct);
            foreach (var key in keys)
            {
                if (!products.ContainsKey(key))
                {
                    return Result.Failure(InputProductErrors.NotFound(key));
                }
            }

            if (context.Units.Local.FindEntry(id)!.Entity.Status != MasterDataStatus.Active
                || products.Values.Any(x => x.Status != MasterDataStatus.Active))
            {
                return Result.Failure(ProductUnitErrors.Inactive);
            }
        }

        return Result.Success();
    }

    public async Task<bool> ConflictsWithUsageAsync(
        IReadOnlyList<InputProductUnit> before, IReadOnlyList<InputProductUnit> after, CancellationToken ct)
    {
        var oldStock = before.Where(x => x.IsStockUnit).ToDictionary(x => x.InputProductId, x => x.UnitId);
        var stock = after.Where(x => x.IsStockUnit).ToDictionary(x => x.InputProductId, x => x.UnitId);
        var ids = oldStock.Keys.Union(stock.Keys).ToArray();
        if (ids.Length == 0)
        {
            return false;
        }

        var purchases = after.Where(x => x.IsPurchaseUnit).ToDictionary(x => (x.InputProductId, x.UnitId), x => x.ConversionFactor);
        // Check all mapped inventories, including zero balances with movement or reservation history.
        var inventories = await context.InventoryItems.AsNoTracking()
            .Where(x => x.InputProductId.HasValue && ids.Contains(x.InputProductId.Value))
            .Select(x => new { ProductId = x.InputProductId!.Value, x.StockUnitId, x.PurchasePackageUnitId, x.ConversionFactor })
            .Distinct().ToListAsync(ct);
        foreach (var item in inventories)
        {
            if (!stock.TryGetValue(item.ProductId, out var unit) || unit != item.StockUnitId
                || (item.PurchasePackageUnitId is null && item.ConversionFactor != 1m)
                || (item.PurchasePackageUnitId is Guid package
                    && purchases.GetValueOrDefault((item.ProductId, package)) != item.ConversionFactor))
            {
                return true;
            }
        }

        var obligations = await context.CampaignItems.AsNoTracking()
            .Where(x => ids.Contains(x.InputProductId) && x.InputCampaign!.Status != InputCampaignStatus.Cancelled
                && (x.InputCampaign.Status != InputCampaignStatus.Purchased
                    || x.InputHandoverLines.Any(line => line.InputHandover!.Status == HandoverStatus.WaitingForConfirmation)
                    || x.PurchasedQuantity == null
                    || x.InputHandoverLines.Sum(line => line.HandoverQuantity) < x.PurchasedQuantity))
            .Select(x => new { x.InputProductId, x.UnitId }).Distinct().ToListAsync(ct);
        var oldPurchases = before.Where(x => x.IsPurchaseUnit).ToDictionary(x => (x.InputProductId, x.UnitId), x => x.ConversionFactor);
        return obligations.Any(x => oldStock.GetValueOrDefault(x.InputProductId) != stock.GetValueOrDefault(x.InputProductId)
            || oldPurchases.GetValueOrDefault((x.InputProductId, x.UnitId)) != purchases.GetValueOrDefault((x.InputProductId, x.UnitId)));
    }

    public async Task ReplaceAsync(Guid id, bool byProduct, IReadOnlyCollection<Guid> changedIds,
        IReadOnlyCollection<InputProductUnit> replacements, CancellationToken ct)
    {
        transaction.EnsureActive();
        var keys = changedIds.ToArray();
        // Release both filtered unique indexes before any new stock/default row can be inserted.
        var affected = byProduct
            ? Links.Where(x => x.InputProductId == id && keys.Contains(x.UnitId))
            : Links.Where(x => x.UnitId == id && keys.Contains(x.InputProductId));
        await affected.ExecuteDeleteAsync(ct);
        await Links.AddRangeAsync(replacements, ct);

        Guid[] productIds = byProduct ? [id] : keys;
        Guid[] unitIds = byProduct ? keys : [id];
        var products = context.InputProducts.Local;
        var units = context.Units.Local;
        foreach (var productId in productIds)
        {
            var entry = products.FindEntry(productId)!;
            if (entry.State != EntityState.Added)
            {
                entry.Property(x => x.ProductName).IsModified = true;
            }
        }

        foreach (var unitId in unitIds)
        {
            var entry = units.FindEntry(unitId)!;
            if (entry.State != EntityState.Added)
            {
                entry.Property(x => x.Name).IsModified = true;
            }
        }
    }
}
