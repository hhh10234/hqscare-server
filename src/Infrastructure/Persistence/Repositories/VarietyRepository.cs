#if !NAME_KEY_DROP
using HQSCare.Application.Features.Varieties;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence.Configurations;
#endif
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

#if NAME_KEY_DROP
internal sealed class VarietyRepository(ApplicationDbContext context)
    : IVarietyRepository
{
    public Task<string?> FindConflictingNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct)
    {
        var key = NormalizedNameKey.Encode(name);
        var scope = context.Varieties.AsNoTracking().Where(v => v.FruitTypeId == fruitTypeId);
        if (excludedId is Guid id)
        {
            scope = scope.Where(v => v.Id != id);
        }

        return scope.Where(v => EF.Property<byte[]>(v, "NormalizedNameKey") == key)
            .Select(v => v.Name)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Variety?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var variety = await context.Varieties.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (variety is not null)
        {
            context.Entry(variety).Property(f => f.RowVersion).OriginalValue = originalRowVersion;
        }

        return variety;
    }

    public Task AddAsync(Variety variety, CancellationToken ct) =>
        context.Varieties.AddAsync(variety, ct).AsTask();
}
#else
internal sealed class VarietyRepository(ApplicationDbContext context, CatalogNameLookupProfile profile = CatalogNameLookupProfile.Bridge)
    : IVarietyRepository, IVarietyLegacyCodes
{
    public Task<string?> FindNameByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct) =>
        context.Varieties.AsNoTracking()
            .Where(v => v.FruitTypeId == fruitTypeId && EF.Property<string>(v, LegacyCatalogCodeConfiguration.Code) == code)
            .Select(v => v.Name).FirstOrDefaultAsync(ct);

    public Task<VarietyNameMatch?> FindByNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct)
    {
        var scope = context.Varieties.AsNoTracking().Where(v => v.FruitTypeId == fruitTypeId);
        if (excludedId is Guid id)
        {
            scope = scope.Where(v => v.Id != id);
        }

        if (profile == CatalogNameLookupProfile.Enforce)
        {
            var key = NormalizedNameKey.Encode(name);
            scope = scope.Where(v => EF.Property<byte[]>(v, "NormalizedNameKey") == key);
        }
        else
        {
            scope = scope.Where(v => v.Name == name);
        }

        return scope.Select(v => new VarietyNameMatch(v.Name, EF.Property<string>(v, LegacyCatalogCodeConfiguration.Code)))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Variety?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var variety = await context.Varieties.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (variety is not null)
        {
            context.Entry(variety).Property(f => f.RowVersion).OriginalValue = originalRowVersion;
        }

        return variety;
    }

    public async Task AddAsync(Variety variety, string code, bool discloseCodeOnConflict, CancellationToken ct)
    {
        var entry = await context.Varieties.AddAsync(variety, ct);
        entry.Property<string>(LegacyCatalogCodeConfiguration.Code).CurrentValue = code;
        if (!discloseCodeOnConflict)
        {
            context.VarietyInsertsWithoutCodeDisclosure.Add(variety.Id);
        }
    }
}
#endif
