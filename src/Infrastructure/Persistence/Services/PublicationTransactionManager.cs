using System.Data;
using HQSCare.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class PublicationTransactionManager(ApplicationDbContext context) : IPublicationTransactionManager
{
    public async Task<IPublicationTransactionScope> BeginPublicationScopeAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        try
        {
            // Parameterized UPDLOCK, HOLDLOCK on the target CropSeason row (SPEC §9.1 / ADR-014)
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM CropSeasons WITH (UPDLOCK, HOLDLOCK) WHERE Id = {cropSeasonId}",
                ct);

            return new PublicationTransactionScope(transaction);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class PublicationTransactionScope(IDbContextTransaction transaction) : IPublicationTransactionScope
    {
        private bool _completed;
        private bool _disposed;

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (_completed)
            {
                return;
            }

            await transaction.CommitAsync(ct);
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
                await transaction.RollbackAsync(ct);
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
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Suppress exceptions during disposal rollback
                }
            }

            await transaction.DisposeAsync();
        }
    }
}
