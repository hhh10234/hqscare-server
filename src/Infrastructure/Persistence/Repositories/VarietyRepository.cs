using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyRepository(ApplicationDbContext context) : IVarietyRepository
{
    public async Task<Variety?> GetByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct = default)
    {
        return await context.Varieties.AsNoTracking()
            .FirstOrDefaultAsync(f => f.FruitTypeId == fruitTypeId && f.Code == code, ct);
    }

    public async Task<Variety?> GetByNameAsync(
        Guid fruitTypeId, string name, Guid? excludedId = null, CancellationToken ct = default)
    {
        return await context.Varieties.AsNoTracking()
            .FirstOrDefaultAsync(f => f.FruitTypeId == fruitTypeId &&
                f.Name == name && (!excludedId.HasValue || f.Id != excludedId.Value), ct);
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

    public async Task AddAsync(Variety variety, CancellationToken ct = default)
    {
        await context.Varieties.AddAsync(variety, ct);
    }
}
