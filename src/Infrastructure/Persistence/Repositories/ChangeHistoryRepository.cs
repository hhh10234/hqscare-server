using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ChangeHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
{
    public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
    {
        await context.ChangeHistories.AddAsync(history, ct);
    }

    public async Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
    {
        await context.ChangeHistories.AddRangeAsync(histories, ct);
    }
}
