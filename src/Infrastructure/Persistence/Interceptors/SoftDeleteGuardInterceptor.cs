using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Infrastructure.Persistence.Interceptors;

internal sealed class SoftDeleteGuardInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        GuardAgainstSoftDelete(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        GuardAgainstSoftDelete(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void GuardAgainstSoftDelete(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        if (context.ChangeTracker.Entries<OutputCommitment>().Any(entry => entry.State == EntityState.Deleted))
        {
            throw new InvalidOperationException("Direct deletion of an output commitment is not allowed. Use the aggregate's withdrawal method instead.");
        }

        foreach (var entry in context.ChangeTracker.Entries<ISoftDeletable>())
        {
            if (entry.State == EntityState.Deleted)
            {
                var entityType = entry.Entity.GetType().Name;
                throw new InvalidOperationException(
                    $"Direct deletion of soft-deletable entity '{entityType}' is not allowed. Use the aggregate's domain method instead.");
            }
        }
    }
}
