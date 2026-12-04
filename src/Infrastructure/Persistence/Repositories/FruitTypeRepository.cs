#if !NAME_KEY_DROP
using HQSCare.Application.Features.FruitTypes;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence.Configurations;
#endif
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

#if NAME_KEY_DROP
internal sealed class FruitTypeRepository(ApplicationDbContext context)
    : IFruitTypeRepository
{
    public Task<string?> FindConflictingNameAsync(string name, Guid? excludedId, CancellationToken ct)
    {
        var key = NormalizedNameKey.Encode(name);
        var scope = context.FruitTypes.AsNoTracking();
        if (excludedId is Guid id)
        {
            scope = scope.Where(f => f.Id != id);
        }

        return scope.Where(f => EF.Property<byte[]>(f, "NormalizedNameKey") == key)
            .Select(f => f.Name)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<FruitType?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var fruitType = await context.FruitTypes.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fruitType is not null)
        {
            context.Entry(fruitType).Property(f => f.RowVersion).OriginalValue = originalRowVersion;
        }

        return fruitType;
    }

    public Task AddAsync(FruitType fruitType, CancellationToken ct) =>
        context.FruitTypes.AddAsync(fruitType, ct).AsTask();
}
#else
internal sealed class FruitTypeRepository(ApplicationDbContext context, CatalogNameLookupProfile profile = CatalogNameLookupProfile.Bridge)
    : IFruitTypeRepository, IFruitTypeLegacyCodes
{
    public Task<string?> FindNameByCodeAsync(string code, CancellationToken ct) =>
        context.FruitTypes.AsNoTracking()
            .Where(f => EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code) == code)
            .Select(f => f.Name)
            .FirstOrDefaultAsync(ct);

    public Task<FruitTypeNameMatch?> FindByNameAsync(string name, Guid? excludedId, CancellationToken ct)
    {
        var scope = context.FruitTypes.AsNoTracking();
        if (excludedId is Guid id)
        {
            scope = scope.Where(f => f.Id != id);
        }

        if (profile == CatalogNameLookupProfile.Enforce)
        {
            var key = NormalizedNameKey.Encode(name);
            scope = scope.Where(f => EF.Property<byte[]>(f, "NormalizedNameKey") == key);
        }
        else
        {
            scope = scope.Where(f => f.Name == name);
        }

        return scope.Select(f => new FruitTypeNameMatch(f.Name, EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code)))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<FruitType?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var fruitType = await context.FruitTypes.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fruitType is not null)
        {
            context.Entry(fruitType).Property(f => f.RowVersion).OriginalValue = originalRowVersion;
        }

        return fruitType;
    }

    public async Task AddAsync(FruitType fruitType, string code, bool discloseCodeOnNameConflict, CancellationToken ct)
    {
        var entry = await context.FruitTypes.AddAsync(fruitType, ct);
        entry.Property<string>(LegacyCatalogCodeConfiguration.Code).CurrentValue = code;
        if (!discloseCodeOnNameConflict)
        {
            context.FruitTypeInsertsWithoutCodeDisclosure.Add(fruitType.Id);
        }
    }
}
#endif
