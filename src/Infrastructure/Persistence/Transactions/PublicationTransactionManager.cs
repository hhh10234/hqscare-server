using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class PublicationTransactionManager(ApplicationDbContext context, OrchardProtocolRollout? protocolRollout = null) : IPublicationTransactionManager
{
    public Task<IPublicationTransactionScope> BeginPublicationScopeAsync(Guid cropSeasonId, CancellationToken ct = default)
        => BeginSeasonWriteScopeAsync(context, [cropSeasonId], IsolationLevel.Serializable, ct);

    public Task<IPublicationTransactionScope> BeginPhiScopeAsync(Guid cropSeasonId, CancellationToken ct = default)
        => BeginSeasonWriteScopeAsync(context, [cropSeasonId], IsolationLevel.ReadCommitted, ct);

    public async Task<IPublicationTransactionScope> BeginCarePlanScopeAsync(Guid cropSeasonId, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("Care plan application requires an owned transaction.");
        }

        var scope = await BeginPhiScopeAsync(cropSeasonId, ct);
        context.CarePlanTransactionId = context.Database.CurrentTransaction!.TransactionId;
        return scope;
    }

    public async Task<IPublicationTransactionScope> BeginProtocolProductsScopeAsync(IReadOnlyList<Guid> inputProductIds, CancellationToken ct)
    {
        var isolation = protocolRollout?.Enabled == true ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted;
        var transaction = await context.Database.BeginTransactionAsync(isolation, ct);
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

    public async Task LockProtocolVarietyAsync(Guid? varietyId, Guid? lifecycleId, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A transaction is required to lock the protocol variety.");
        }

        if (varietyId is { } id)
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM Varieties WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}", ct);
        }
        else if (lifecycleId is { } protocolId)
        {
            // Resolve the immutable variety before taking its lock without holding a shared lock on
            // the protocol row. Otherwise a second publisher can block the first one's draft update.
            var protocolVarietyId = await context.Database.SqlQuery<Guid?>(
                $"SELECT [VarietyId] AS [Value] FROM [dbo].[VarietyLifecycles] WITH (READCOMMITTED) WHERE [Id] = {protocolId}")
                .SingleOrDefaultAsync(ct);
            if (protocolVarietyId is { } resolvedId)
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM Varieties WITH (UPDLOCK, HOLDLOCK) WHERE Id = {resolvedId}", ct);
            }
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
