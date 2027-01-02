using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class OrchardBoundaryLock(ApplicationDbContext context) : IOrchardBoundaryLock
{
    public Task<bool> AcquireAsync(CancellationToken ct = default)
    {
        var transaction = context.Database.CurrentTransaction
            ?? throw new InvalidOperationException("An active spatial transaction is required for the orchard boundary lock.");

        // Transaction ownership retains this lock through the outer unit-of-work commit or rollback.
        return SpatialTransactionManager.AcquireAppLockAsync(transaction, "Orchard_Boundary_Global", ct);
    }
}
