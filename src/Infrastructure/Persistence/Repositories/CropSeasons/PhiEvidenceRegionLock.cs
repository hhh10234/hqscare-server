using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal static class PhiEvidenceRegionLock
{
    internal static async Task AcquireIfInTransactionAsync(ApplicationDbContext context, Guid zoneId, CancellationToken ct)
    {
        if (context.Database.IsSqlServer() && context.Database.CurrentTransaction is not null)
        {
            // Evidence and assessments can span crop seasons when applications affect the same physical region.
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM dbo.Zones WITH (UPDLOCK, HOLDLOCK) WHERE Id = {zoneId}", ct);
        }
    }
}
