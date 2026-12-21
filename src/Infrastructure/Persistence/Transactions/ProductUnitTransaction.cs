using System.Text.Json;
using HQSCare.Application.Features.InputProducts.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class ProductUnitTransaction(ApplicationDbContext context) : IProductUnitTransaction
{
    private IDbContextTransaction? _owned;
    private Guid? _transactionId;

    internal bool IsActive => _transactionId.HasValue;

    internal async Task BeginAsync(CancellationToken ct)
    {
        if (System.Transactions.Transaction.Current is not null)
        {
            throw new InvalidOperationException("Product unit operations require an explicit database transaction.");
        }

        if (IsActive)
        {
            EnsureActive();
        }
        else if (context.Database.CurrentTransaction is null)
        {
            _owned = await context.Database.BeginTransactionAsync(ct);
        }

        _transactionId = context.Database.CurrentTransaction!.TransactionId;
    }

    internal async Task LockAsync(IReadOnlyCollection<Guid> productIds, bool write, CancellationToken ct)
    {
        EnsureActive();
        if (productIds.Count == 0)
        {
            return;
        }

        // One round trip, deterministic order, including products without any edges yet.
        var mode = write ? "Exclusive" : "Shared";
        var ids = JsonSerializer.Serialize(productIds);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int, @resource nvarchar(255);
            DECLARE products CURSOR LOCAL FAST_FORWARD FOR
                SELECT N'HQSCare.InputProductUnits:' + [value] FROM OPENJSON({ids}) ORDER BY [value];
            OPEN products;
            FETCH NEXT FROM products INTO @resource;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                EXEC @result = sys.sp_getapplock @Resource = @resource,
                    @LockMode = {mode}, @LockOwner = 'Transaction', @LockTimeout = 5000;
                IF @result IN (-1, -3) THROW 51041, 'Product unit lock unavailable.', 1;
                IF @result = -2 THROW 50000, 'Product unit lock request canceled.', 1;
                IF @result < 0 THROW 50000, 'Product unit lock request failed.', 2;
                FETCH NEXT FROM products INTO @resource;
            END;
            CLOSE products;
            DEALLOCATE products;
            """, ct);
    }

    public bool IsConflict(Exception exception) => IsActive &&
        (exception is SqlException { Number: 1205 or 1222 or 51041 }
         || exception is DbUpdateException { InnerException: SqlException { Number: 1205 or 1222 } });

    internal void EnsureActive()
    {
        if (!IsActive || context.Database.CurrentTransaction?.TransactionId != _transactionId)
        {
            throw new InvalidOperationException("The product unit lock must be held through SaveChanges.");
        }
    }

    internal async Task CommitOwnedAsync(CancellationToken ct)
    {
        EnsureActive();
        if (_owned is { } transaction)
        {
            await transaction.CommitAsync(ct);
            _owned = null;
            await transaction.DisposeAsync();
        }

        _transactionId = null;
    }

    public async Task AbortAsync(CancellationToken ct)
    {
        if (_owned is { } transaction)
        {
            _owned = null;
            await UnitOfWorkTransactionCleanup.TryRollbackAsync(transaction);
            context.ChangeTracker.Clear();
            await transaction.DisposeAsync();
        }

        _transactionId = null;
    }
}
