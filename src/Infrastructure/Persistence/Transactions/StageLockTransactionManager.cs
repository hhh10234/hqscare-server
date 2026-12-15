using System.Data;
using System.Runtime.CompilerServices;
using HQSCare.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal static class StageLockTransactionTracker
{
    private sealed class Holder
    {
        public Guid? ActiveTransactionId { get; set; }
    }

    private static readonly ConditionalWeakTable<DbContext, Holder> Table = new();

    public static void MarkActive(DbContext context, Guid transactionId) =>
        Table.GetOrCreateValue(context).ActiveTransactionId = transactionId;

    public static bool IsActive(DbContext context, Guid transactionId) =>
        Table.TryGetValue(context, out var holder) && holder.ActiveTransactionId == transactionId;

    public static void Clear(DbContext context, Guid transactionId)
    {
        if (Table.TryGetValue(context, out var holder) && holder.ActiveTransactionId == transactionId)
        {
            holder.ActiveTransactionId = null;
        }
    }
}

internal sealed class StageLockTransactionManager(ApplicationDbContext context)
    : IStageLockTransactionManager, IAsyncDisposable
{
    private readonly List<StageLockTransactionScope> _scopes = [];

    public Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default)
        => BeginAsync(cropSeasonStageId, null, ct);

    public Task<IStageLockTransactionScope> BeginStageAndSeasonLockAsync(Guid cropSeasonStageId, Guid cropSeasonId, CancellationToken ct)
        => BeginAsync(cropSeasonStageId, cropSeasonId, ct);

    public Task<IStageLockTransactionScope> BeginSeasonLockAsync(Guid cropSeasonId, CancellationToken ct)
        => BeginAsync(null, cropSeasonId, ct);

    private async Task<IStageLockTransactionScope> BeginAsync(Guid? cropSeasonStageId, Guid? cropSeasonId, CancellationToken ct)
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        StageLockTransactionTracker.MarkActive(context, transaction.TransactionId);

        try
        {
            if (cropSeasonStageId is { } stageId)
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM CropSeasonStages WITH (UPDLOCK, HOLDLOCK) WHERE Id = {stageId}", ct);
            }

            if (cropSeasonId.HasValue)
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM CropSeasons WITH (UPDLOCK, HOLDLOCK) WHERE Id = {cropSeasonId.Value}", ct);
            }

            var scope = new StageLockTransactionScope(context, transaction);
            _scopes.Add(scope);
            return scope;
        }
        catch
        {
            StageLockTransactionTracker.Clear(context, transaction.TransactionId);
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch
            {
                // Preserve primary lock acquisition failure.
            }

            await transaction.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var scope in _scopes)
        {
            await scope.DisposeAsync();
        }
    }

    private sealed class StageLockTransactionScope(
        ApplicationDbContext context,
        IDbContextTransaction transaction) : IStageLockTransactionScope
    {
        private bool _completed;
        private bool _disposed;

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (_completed || _disposed || !StageLockTransactionTracker.IsActive(context, transaction.TransactionId))
            {
                _completed = true;
                return;
            }

            await transaction.CommitAsync(ct);
            _completed = true;
            StageLockTransactionTracker.Clear(context, transaction.TransactionId);
        }

        public async Task RollbackAsync(CancellationToken ct = default)
        {
            if (_completed || _disposed || !StageLockTransactionTracker.IsActive(context, transaction.TransactionId))
            {
                _completed = true;
                return;
            }

            try
            {
                await transaction.RollbackAsync(ct);
            }
            catch
            {
                // Transaction may already be rolled back on fault.
            }
            finally
            {
                _completed = true;
                StageLockTransactionTracker.Clear(context, transaction.TransactionId);
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (!StageLockTransactionTracker.IsActive(context, transaction.TransactionId))
            {
                _completed = true;
                return;
            }

            if (!_completed)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Suppress exceptions during disposal rollback.
                }
            }

            StageLockTransactionTracker.Clear(context, transaction.TransactionId);
            await transaction.DisposeAsync();
        }
    }
}
