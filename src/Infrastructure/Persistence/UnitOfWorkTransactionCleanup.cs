using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence;

internal static class UnitOfWorkTransactionCleanup
{
    internal static async Task TryRollbackAsync(IDbContextTransaction tx)
    {
        try
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
        catch
        {
        }
    }
}
