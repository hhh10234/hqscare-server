using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FruitTypeRepository(ApplicationDbContext context) : IFruitTypeRepository
{
    public async Task<FruitType?> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        return await context.FruitTypes.AsNoTracking().FirstOrDefaultAsync(f => f.Code == code, ct);
    }

    public async Task<FruitType?> GetByNameAsync(
        string name, Guid? excludedId = null, CancellationToken ct = default)
    {
        return await context.FruitTypes.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Name == name && (!excludedId.HasValue || f.Id != excludedId.Value), ct);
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

    public async Task AddAsync(FruitType fruitType, CancellationToken ct = default)
    {
        await context.FruitTypes.AddAsync(fruitType, ct);
    }
}
