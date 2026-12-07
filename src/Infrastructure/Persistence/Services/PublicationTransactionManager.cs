using System.Data;
using HQSCare.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class PublicationTransactionManager(ApplicationDbContext context) : IPublicationTransactionManager
{
    public Task<IPublicationTransactionScope> BeginPublicationScopeAsync(Guid cropSeasonId, CancellationToken ct = default)
        => BeginSeasonWriteScopeAsync(context, [cropSeasonId], IsolationLevel.Serializable, ct);

    public Task<IPublicationTransactionScope> BeginPhiScopeAsync(Guid cropSeasonId, CancellationToken ct = default)
        => BeginSeasonWriteScopeAsync(context, [cropSeasonId], IsolationLevel.ReadCommitted, ct);

    public async Task<IPublicationTransactionScope> BeginProtocolProductsScopeAsync(IReadOnlyList<Guid> inputProductIds, CancellationToken ct)
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var scope = new PublicationTransactionScope(transaction, null);
        try
        {
            foreach (var productId in inputProductIds.Order())
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM InputProducts WITH (HOLDLOCK) WHERE Id = {productId}", ct);
            }

            return scope;
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    internal static Task<IPublicationTransactionScope> BeginHarvestCorrectionScopeAsync(
        ApplicationDbContext context, IReadOnlyList<Guid> cropSeasonIds, CancellationToken ct)
        => BeginSeasonWriteScopeAsync(context, cropSeasonIds, IsolationLevel.ReadCommitted, ct);

    private static async Task<IPublicationTransactionScope> BeginSeasonWriteScopeAsync(
        ApplicationDbContext context, IReadOnlyList<Guid> cropSeasonIds, IsolationLevel isolationLevel, CancellationToken ct)
    {
        var transaction = context.Database.CurrentTransaction;
        string? savepointName = null;
        if (transaction is null)
        {
            transaction = await context.Database.BeginTransactionAsync(isolationLevel, ct);
        }
        else
        {
            if (isolationLevel == IsolationLevel.Serializable
                && transaction.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
            {
                throw new InvalidOperationException("Publication requires a serializable transaction.");
            }

            // A caller-owned transaction may contain prior writes, and EF disables automatic savepoints with MARS.
            savepointName = Guid.NewGuid().ToString("N");
            await transaction.CreateSavepointAsync(savepointName, ct);
        }

        var scope = new PublicationTransactionScope(transaction, savepointName);
        try
        {
            // Keep publication, PHI evidence and harvest or delivery writes serialized on the same season row.
            foreach (var cropSeasonId in cropSeasonIds)
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM CropSeasons WITH (UPDLOCK, HOLDLOCK) WHERE Id = {cropSeasonId}",
                    ct);
            }

            return scope;
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    private sealed class PublicationTransactionScope(IDbContextTransaction transaction, string? savepointName)
        : IPublicationTransactionScope
    {
        private bool _completed;
        private bool _disposed;

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (_completed)
            {
                return;
            }

            if (savepointName is null)
            {
                await transaction.CommitAsync(ct);
            }

            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken ct = default)
        {
            if (_completed)
            {
                return;
            }

            try
            {
                if (savepointName is null)
                {
                    await transaction.RollbackAsync(ct);
                }
                else
                {
                    await transaction.RollbackToSavepointAsync(savepointName, ct);
                }
            }
            finally
            {
                _completed = true;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (!_completed)
            {
                try
                {
                    await RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Suppress exceptions during disposal rollback
                }
            }

            if (savepointName is null)
            {
                await transaction.DisposeAsync();
            }
        }
    }
}
