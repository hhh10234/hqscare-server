using System.Data;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PasswordResetRepository(
    ApplicationDbContext context,
    TimeProvider? timeProvider = null)
    : IPasswordResetRepository
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<PasswordResetCoordination?> GetCoordinationByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.PasswordResetCoordinations
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);
    }

    public async Task AddCoordinationAsync(PasswordResetCoordination coordination, CancellationToken ct = default)
    {
        await context.PasswordResetCoordinations.AddAsync(coordination, ct);
    }

    public async Task AddDeliveryAsync(PasswordResetDelivery delivery, CancellationToken ct = default)
    {
        await context.PasswordResetDeliveries.AddAsync(delivery, ct);
    }

    public async Task<PasswordResetDelivery?> GetPendingOrExpiredLeaseDeliveryAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        return await context.PasswordResetDeliveries
            .Where(d => d.Status == PasswordResetDeliveryStatus.Pending
                || (d.Status == PasswordResetDeliveryStatus.Claimed && d.LeaseExpiresAtUtc <= utcNow))
            .OrderBy(d => d.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PasswordResetDelivery?> GetDeliveryByIdAsync(Guid deliveryId, CancellationToken ct = default)
    {
        return await context.PasswordResetDeliveries
            .FirstOrDefaultAsync(d => d.Id == deliveryId, ct);
    }

    public async Task<int> PurgeDiscardedDeliveriesAsync(DateTimeOffset olderThanUtc, int batchSize, CancellationToken ct = default)
    {
        if (batchSize <= 0)
        {
            return 0;
        }

        var toDelete = await context.PasswordResetDeliveries
            .Where(d => d.Status == PasswordResetDeliveryStatus.Discarded && d.CreatedAt < olderThanUtc)
            .OrderBy(d => d.CreatedAt)
            .Take(batchSize)
            .ToListAsync(ct);

        if (toDelete.Count == 0)
        {
            return 0;
        }

        context.PasswordResetDeliveries.RemoveRange(toDelete);
        await context.SaveChangesAsync(ct);
        return toDelete.Count;
    }

    public async Task<PasswordResetBarrierResult> ExecuteWithActivationLockAsync(
        Guid userId,
        Guid deliveryId,
        int generation,
        int attemptNumber,
        string leaseOwner,
        DateTimeOffset utcNow,
        Func<Task<bool>> onLockAcquiredAndVerified,
        Func<int, Task>? whileHoldingLockHook = null,
        CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var coordination = await context.PasswordResetCoordinations
                .FromSqlInterpolated($"SELECT * FROM PasswordResetCoordinations WITH (UPDLOCK, ROWLOCK) WHERE UserId = {userId}")
                .AsNoTracking()
                .FirstOrDefaultAsync(ct);

            if (coordination is null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return PasswordResetBarrierResult.CoordinationNotFound();
            }

            if (generation < coordination.LatestCommittedGeneration)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return PasswordResetBarrierResult.StaleGeneration(coordination.LatestCommittedGeneration);
            }

            var freshDelivery = await context.PasswordResetDeliveries
                .FromSqlInterpolated($"SELECT * FROM PasswordResetDeliveries WITH (UPDLOCK, ROWLOCK) WHERE Id = {deliveryId}")
                .AsNoTracking()
                .FirstOrDefaultAsync(ct);

            if (freshDelivery is null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return PasswordResetBarrierResult.DeliveryNotFound();
            }

            // R1 fix: Evaluate lease according to current UTC time acquired AFTER SQL locks are established
            var currentUtcNow = _timeProvider.GetUtcNow();
            var effectiveUtcNow = utcNow > currentUtcNow ? utcNow : currentUtcNow;
            if (freshDelivery.LeaseExpiresAtUtc <= effectiveUtcNow)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return PasswordResetBarrierResult.LeaseExpired();
            }

            if (freshDelivery.Status != PasswordResetDeliveryStatus.Claimed
                || freshDelivery.AttemptNumber != attemptNumber
                || freshDelivery.LeaseOwner != leaseOwner)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return PasswordResetBarrierResult.FencingLostLease();
            }

            if (whileHoldingLockHook is not null)
            {
                var currentSpid = await context.Database.SqlQueryRaw<int>("SELECT CAST(@@SPID AS int) as Value").FirstOrDefaultAsync(ct);
                await whileHoldingLockHook(currentSpid);
            }

            var activated = await onLockAcquiredAndVerified();
            if (!activated)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return PasswordResetBarrierResult.ActivationFailed("RedisActivationRejected");
            }

            var trackedEntry = context.ChangeTracker.Entries<PasswordResetDelivery>()
                .FirstOrDefault(e => e.Entity.Id == deliveryId);

            if (trackedEntry is not null)
            {
                trackedEntry.OriginalValues.SetValues(freshDelivery);
                trackedEntry.CurrentValues.SetValues(freshDelivery);
                trackedEntry.Entity.MarkActivated();
            }
            else
            {
                context.PasswordResetDeliveries.Attach(freshDelivery);
                freshDelivery.MarkActivated();
            }

            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return PasswordResetBarrierResult.Succeeded();
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
