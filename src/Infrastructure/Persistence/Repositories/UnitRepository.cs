using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class UnitRepository(ApplicationDbContext context) : IUnitRepository
{
    public async Task<Unit?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Units.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);
    }

    public async Task<Unit?> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        return await context.Units.AsNoTracking().FirstOrDefaultAsync(f => f.Code == code, ct);
    }

    public async Task<Unit?> GetByNameAsync(
        string name, Guid? excludedId = null, CancellationToken ct = default)
    {
        return await context.Units.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Name == name && (!excludedId.HasValue || f.Id != excludedId.Value), ct);
    }

    public async Task<Unit?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var unit = await context.Units.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (unit is not null)
        {
            context.Entry(unit).Property(f => f.RowVersion).OriginalValue = originalRowVersion;
        }

        return unit;
    }

    public async Task AddAsync(Unit unit, CancellationToken ct = default)
    {
        await context.Units.AddAsync(unit, ct);
    }
}
