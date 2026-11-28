using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyRepository(ApplicationDbContext context) : IVarietyRepository, IVarietyLegacyCodes
{
    public Task<string?> FindNameByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct) =>
        context.Varieties.AsNoTracking()
            .Where(v => v.FruitTypeId == fruitTypeId && EF.Property<string>(v, LegacyCatalogCodeConfiguration.Code) == code)
            .Select(v => v.Name).FirstOrDefaultAsync(ct);

    public Task<VarietyNameMatch?> FindByNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct) =>
        context.Varieties.AsNoTracking()
            .Where(v => v.FruitTypeId == fruitTypeId && v.Name == name && (!excludedId.HasValue || v.Id != excludedId.Value))
            .Select(v => new VarietyNameMatch(v.Name, EF.Property<string>(v, LegacyCatalogCodeConfiguration.Code)))
            .FirstOrDefaultAsync(ct);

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
