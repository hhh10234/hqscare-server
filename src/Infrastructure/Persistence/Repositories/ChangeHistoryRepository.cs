using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ChangeHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
{
    public async Task AddAsync(ChangeHistory changeHistory, CancellationToken ct = default)
    {
        await context.ChangeHistories.AddAsync(changeHistory, ct);
    }
}
