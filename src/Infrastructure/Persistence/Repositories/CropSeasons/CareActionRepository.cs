using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CareActionRepository(ApplicationDbContext context) : ICareActionRepository
{
    public async Task<CareAction?> GetByIdWithOwnershipGraphAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CareActions
            .Include(a => a.SeasonalStage)
                .ThenInclude(ss => ss!.LifecycleStage)
                    .ThenInclude(ls => ls!.VarietyLifecycle)
                        .ThenInclude(vl => vl!.Adoptions)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
    }
}
