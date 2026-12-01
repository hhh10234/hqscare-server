using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class WorkerRepository(ApplicationDbContext context)
    : IWorkerRepository
{
    public async Task<Worker?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Workers
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<Worker?> GetByPhoneNumberAsync(
        Guid memberOrchardId,
        string phoneNumber,
        CancellationToken ct = default)
    {
        return await context.Workers
            .FirstOrDefaultAsync(
                x => x.MemberOrchardId == memberOrchardId && x.PhoneNumber == phoneNumber,
                ct);
    }

    public async Task<bool> ExistsByPhoneNumberAsync(Guid memberOrchardId, string phoneNumber, CancellationToken ct = default)
    {
        return await context.Workers
            .AnyAsync(x => x.MemberOrchardId == memberOrchardId && x.PhoneNumber == phoneNumber, ct);
    }

    public async Task AddAsync(Worker worker, CancellationToken ct = default)
    {
        await context.Workers.AddAsync(worker, ct);
    }
}
