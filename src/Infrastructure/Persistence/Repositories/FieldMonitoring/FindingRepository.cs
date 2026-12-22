using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FindingRepository(ApplicationDbContext context)
    : IFindingRepository
{
    public Task<bool> HasCorrectiveTasksAsync(Guid id, CancellationToken ct) =>
        context.CareTasks.AnyAsync(task => task.FindingId == id, ct);

    public async Task<Finding?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Findings
            .Include(x => x.AffectedZone)
            .Include(x => x.AffectedRow)
                .ThenInclude(r => r!.Zone)
            .Include(x => x.AffectedPlant)
                .ThenInclude(p => p!.PlantPosition)
                    .ThenInclude(pp => pp!.PlantingRow)
                        .ThenInclude(r => r!.Zone)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<Finding?> GetWithObservationsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Findings
            .Include(x => x.Observations)
            .Include(x => x.AffectedZone)
            .Include(x => x.AffectedRow)
                .ThenInclude(r => r!.Zone)
            .Include(x => x.AffectedPlant)
                .ThenInclude(p => p!.PlantPosition)
                    .ThenInclude(pp => pp!.PlantingRow)
                        .ThenInclude(r => r!.Zone)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(Finding finding, CancellationToken ct = default)
    {
        await context.Findings.AddAsync(finding, ct);
    }

    public void TouchRowVersion(Finding finding, byte[] expectedRowVersion)
    {
        var entry = context.Entry(finding);
        entry.Property(x => x.RowVersion).OriginalValue = expectedRowVersion;
        entry.Property(x => x.Status).IsModified = true;

        foreach (var obs in finding.Observations)
        {
            var obsEntry = context.Entry(obs);
            if (obsEntry.State is EntityState.Detached or EntityState.Modified)
            {
                obsEntry.State = EntityState.Added;
            }
        }
    }
}
