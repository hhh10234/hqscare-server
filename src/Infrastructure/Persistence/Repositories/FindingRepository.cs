using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FindingRepository(ApplicationDbContext context)
    : IFindingRepository
{
    public async Task<Finding?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Findings
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<Finding?> GetWithObservationsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Findings
            .Include(x => x.Observations)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(Finding finding, CancellationToken ct = default)
    {
        await context.Findings.AddAsync(finding, ct);
    }
}
