using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.InputProducts.Common;

internal sealed class ProductUnitCatalog(
    IInputProductUnitRepository repository,
    IChangeHistoryRepository history,
    ICurrentUser currentUser,
    TimeProvider clock) : IProductUnitCatalog
{
    public Task<Result> SetForUnitAsync(Guid unitId, IReadOnlyList<ProductUnitChoice> links, CancellationToken ct) =>
        SetAsync(unitId, false, links, ct);

    public Task<Result> SetForProductAsync(Guid productId, IReadOnlyList<ProductUnitChoice> links, CancellationToken ct) =>
        SetAsync(productId, true, links, ct);

    public Task<Result> CheckUnitDeactivationAsync(Guid unitId, CancellationToken ct) =>
        CheckDeactivationAsync(unitId, false, ct);

    public Task<Result> CheckProductDeactivationAsync(Guid productId, CancellationToken ct) =>
        CheckDeactivationAsync(productId, true, ct);

    private async Task<Result> CheckDeactivationAsync(Guid id, bool byProduct, CancellationToken ct)
    {
        var locked = await repository.LockRootAsync(id, byProduct, [], ct);
        if (locked.IsFailure)
        {
            return locked;
        }

        return await repository.HasLinksAsync(id, byProduct, ct)
            ? Result.Failure(ProductUnitErrors.InUse)
            : Result.Success();
    }

    private async Task<Result> SetAsync(Guid id, bool byProduct, IReadOnlyList<ProductUnitChoice> links, CancellationToken ct)
    {
        var desired = new Dictionary<Guid, InputProductUnit>();
        foreach (var link in links)
        {
            var pair = InputProductUnit.Create(byProduct ? id : link.Id, byProduct ? link.Id : id,
                link.IsStockUnit, link.IsPurchaseUnit, link.ConversionFactor, link.IsDefaultPurchase);
            if (pair.IsFailure)
            {
                return Result.Failure(pair.Error);
            }

            if (!desired.TryAdd(link.Id, pair.Value))
            {
                return Result.Failure(ProductUnitErrors.InvalidConfiguration);
            }
        }

        var locked = await repository.LockRootAsync(id, byProduct, desired.Keys, ct);
        if (locked.IsFailure)
        {
            return locked;
        }

        var before = await repository.LoadAffectedAsync(byProduct ? [id] : desired.Keys, byProduct ? null : id, ct);
        var previous = before.Where(x => byProduct || x.UnitId == id)
            .ToDictionary(x => byProduct ? x.UnitId : x.InputProductId);
        var changed = previous.Keys.Union(desired.Keys)
            .Where(key => !previous.TryGetValue(key, out var old) || !desired.TryGetValue(key, out var next)
                || !old.HasSameRoles(next)).Order().ToArray();
        if (changed.Length == 0)
        {
            return Result.Success();
        }

        // A unit replacement owns just one edge per product. Retain all other units, even on removal.
        var after = before.Where(x => !byProduct && x.UnitId != id).Concat(desired.Values).ToArray();
        foreach (var group in after.GroupBy(x => x.InputProductId))
        {
            var valid = InputProductUnitRules.Validate(group.ToArray());
            if (valid.IsFailure)
            {
                return valid;
            }
        }

        var partners = await repository.CheckPartnersAsync(id, changed, byProduct, ct);
        if (partners.IsFailure)
        {
            return partners;
        }

        if (await repository.ConflictsWithUsageAsync(before, after, ct))
        {
            return Result.Failure(ProductUnitErrors.InUse);
        }

        var histories = new List<ChangeHistory>();
        var now = clock.GetUtcNow();
        var actor = currentUser.Id;
        foreach (var key in changed)
        {
            var oldValues = Snapshot(previous.GetValueOrDefault(key));
            var newValues = Snapshot(desired.GetValueOrDefault(key));
            histories.Add(ChangeHistory.Create(nameof(InputProduct), byProduct ? id : key, "Update",
                nameof(InputProduct.UnitLinks), oldValues, newValues, null, actor, ActorType.User, now));
            histories.Add(ChangeHistory.Create(nameof(Unit), byProduct ? key : id, "Update",
                nameof(Unit.InputProductLinks), oldValues, newValues, null, actor, ActorType.User, now));
        }

        var replacements = changed.Where(desired.ContainsKey).Select(key => desired[key]).ToArray();
        await repository.ReplaceAsync(id, byProduct, changed, replacements, ct);
        await history.AddRangeAsync(histories, ct);
        return Result.Success();
    }

    private static string? Snapshot(InputProductUnit? link) => link is null ? null : JsonSerializer.Serialize(new
    {
        link.InputProductId, link.UnitId, link.IsStockUnit, link.IsPurchaseUnit,
        link.ConversionFactor, link.IsDefaultPurchase
    });
}
