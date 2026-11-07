using HQSCare.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class AuditIpRetentionStore(ApplicationDbContext context) : IAuditIpRetentionStore
{
    private const int _batchSize = 500;

    public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
    {
        var ids = context.ChangeHistories
            .AsNoTracking()
            .Where(history => history.ClientIp != null && history.ChangedAt <= cutoffUtc)
            .OrderBy(history => history.ChangedAt)
            .ThenBy(history => history.Id)
            .Take(_batchSize)
            .Select(history => history.Id);

        // Repeat the guard on the UPDATE so another node clearing these rows is harmless.
        return context.ChangeHistories
            .Where(history => history.ClientIp != null && history.ChangedAt <= cutoffUtc
                && ids.Contains(history.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(history => history.ClientIp, (string?)null), ct);
    }

    public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        => context.ChangeHistories
            .AsNoTracking()
            .AnyAsync(history => history.ClientIp != null && history.ChangedAt <= cutoffUtc, ct);
}
