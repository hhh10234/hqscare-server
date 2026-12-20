using HQSCare.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class AuditIpRetentionStore(ApplicationDbContext context) : IAuditIpRetentionStore
{
    private const int _batchSize = 500;

    public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
    {
        // Lock qualifying keys on IX_ChangeHistories_ChangedAt_Id in deterministic (ChangedAt, Id) order
        // before seeking PK_ChangeHistories by Id, preventing cross-index lock inversion deadlocks (SQL 1205)
        // across concurrent retention instances while leaving active audit INSERTs unblocked.
        return context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE [c]
            SET [c].[ClientIp] = NULL
            FROM [ChangeHistories] AS [c] WITH (ROWLOCK, FORCESEEK ([PK_ChangeHistories] ([Id])))
            WHERE [c].[ClientIp] IS NOT NULL AND [c].[ChangedAt] <= {cutoffUtc} AND [c].[Id] IN (
                SELECT TOP ({_batchSize}) [c0].[Id]
                FROM [ChangeHistories] AS [c0] WITH (UPDLOCK, ROWLOCK, INDEX ([IX_ChangeHistories_ChangedAt_Id]))
                WHERE [c0].[ClientIp] IS NOT NULL AND [c0].[ChangedAt] <= {cutoffUtc}
                ORDER BY [c0].[ChangedAt], [c0].[Id]
            )
            OPTION (MAXDOP 1);
            """, ct);
    }

    public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        => context.ChangeHistories
            .AsNoTracking()
            .AnyAsync(history => history.ClientIp != null && history.ChangedAt <= cutoffUtc, ct);
}
