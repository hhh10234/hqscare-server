using HQSCare.Application.Features.FruitTypes;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FruitTypeRepository(ApplicationDbContext context) : IFruitTypeRepository, IFruitTypeLegacyCodes
{
    public Task<string?> FindNameByCodeAsync(string code, CancellationToken ct) =>
        context.FruitTypes.AsNoTracking()
            .Where(f => EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code) == code)
            .Select(f => f.Name)
            .FirstOrDefaultAsync(ct);

    public Task<FruitTypeNameMatch?> FindByNameAsync(string name, Guid? excludedId, CancellationToken ct) =>
        context.FruitTypes.AsNoTracking()
            .Where(f => f.Name == name && (!excludedId.HasValue || f.Id != excludedId.Value))
            .Select(f => new FruitTypeNameMatch(f.Name, EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code)))
            .FirstOrDefaultAsync(ct);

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
