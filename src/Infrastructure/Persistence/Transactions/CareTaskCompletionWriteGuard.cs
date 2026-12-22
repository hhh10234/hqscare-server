using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Pure in-memory EF Core ChangeTracker guard executed prior to SaveChanges DML:
/// (1) forces parent CareTask scalar touch (Status IsModified) when adding ProgressUpdate on Unchanged CareTask,
/// (2) enforces CompletionRevision monotonic increment alongside CompletionPayload mutations, and
/// (3) prevents Ready projection heads from staying out of sync with mutated CompletionPayload/Revision.
/// </summary>
internal static class CareTaskCompletionWriteGuard
{
    public static void PrepareAndValidate(ApplicationDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        dbContext.ChangeTracker.DetectChanges();

        var addedProgressTaskIds = dbContext.ChangeTracker.Entries<ProgressUpdate>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity.CareTaskId)
            .ToHashSet();

        var trackedHeads = dbContext.ChangeTracker.Entries<CareTaskCompletionProjectionHead>()
            .Where(e => e.State is not EntityState.Deleted and not EntityState.Detached)
            .ToDictionary(e => e.Entity.CareTaskId, e => e.Entity);

        foreach (var taskEntry in dbContext.ChangeTracker.Entries<CareTask>())
        {
            if (taskEntry.State is EntityState.Deleted or EntityState.Detached)
            {
                continue;
            }

            if (addedProgressTaskIds.Contains(taskEntry.Entity.Id)
                && taskEntry.State is EntityState.Unchanged or EntityState.Modified
                && !taskEntry.Property(t => t.Status).IsModified)
            {
                taskEntry.Property(t => t.Status).IsModified = true;
            }

            var revisionEntry = taskEntry.Property(t => t.CompletionRevision);
            var payloadEntry = taskEntry.Property(t => t.CompletionPayload);

            var payloadMutated = taskEntry.State == EntityState.Modified && payloadEntry.IsModified;
            var revisionMutated = taskEntry.State == EntityState.Modified && revisionEntry.IsModified;

            if (payloadMutated)
            {
                if (!revisionMutated)
                {
                    throw new InvalidOperationException(
                        $"CareTask '{taskEntry.Entity.Id}' mutated CompletionPayload without incrementing CompletionRevision.");
                }

                var originalRevision = revisionEntry.OriginalValue;
                var currentRevision = taskEntry.Entity.CompletionRevision;
                if (currentRevision != checked(originalRevision + 1L))
                {
                    throw new InvalidOperationException(
                        $"CareTask '{taskEntry.Entity.Id}' CompletionRevision must increment by 1 alongside CompletionPayload mutation.");
                }
            }

            if ((payloadMutated || revisionMutated)
                && trackedHeads.TryGetValue(taskEntry.Entity.Id, out var head)
                && head.Status == ProjectionHeadStatus.Ready
                && head.CoveredCompletionRevision != taskEntry.Entity.CompletionRevision)
            {
                throw new InvalidOperationException(
                    $"Ready projection head for CareTask '{taskEntry.Entity.Id}' is out of sync with CompletionRevision {taskEntry.Entity.CompletionRevision}.");
            }
        }
    }
}
