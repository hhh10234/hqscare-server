using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CareTaskRepository(ApplicationDbContext context)
    : ICareTaskRepository
{
    public async Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CareTasks
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<CareTask?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var careTask = await context.CareTasks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (careTask is not null)
        {
            context.Entry(careTask).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return careTask;
    }

    public async Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CareTasks
            .Include(x => x.TargetPlants)
                .ThenInclude(tp => tp.Plant)
            .Include(x => x.AssignedWorkers)
                .ThenInclude(aw => aw.Worker)
            .Include(x => x.Resources)
                .ThenInclude(r => r.InventoryItem)
            .Include(x => x.ProgressUpdates)
            .Include(x => x.ExpectedCare)
                .ThenInclude(ec => ec!.CareAction)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default)
    {
        return await context.CareTasks
            .AnyAsync(x => x.FindingId == findingId
                && x.Status != CareTaskStatus.Verified
                && x.Status != CareTaskStatus.Cancelled, ct);
    }

    public async Task AddAsync(CareTask careTask, CancellationToken ct = default)
    {
        await context.CareTasks.AddAsync(careTask, ct);
    }
}
