using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MemberOrchardRepository(ApplicationDbContext context)
    : IMemberOrchardRepository
{
    public async Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var orchard = await context.MemberOrchards.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (orchard is not null)
        {
            context.Entry(orchard).Property(o => o.RowVersion).OriginalValue = originalRowVersion;
        }

        return orchard;
    }

    public async Task<MemberOrchard?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default)
    {
        return await context.MemberOrchards.AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrchardCode == normalizedCode, ct);
    }

    public async Task<MemberOrchard?> GetByNameAsync(
        string name, Guid? excludedId = null, CancellationToken ct = default)
    {
        return await context.MemberOrchards.AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrchardName == name && (!excludedId.HasValue || o.Id != excludedId.Value), ct);
    }

    public async Task AddAsync(MemberOrchard orchard, CancellationToken ct = default)
    {
        await context.MemberOrchards.AddAsync(orchard, ct);
    }

    public async Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .FirstOrDefaultAsync(o => o.Id == id, ct);
    }
}
