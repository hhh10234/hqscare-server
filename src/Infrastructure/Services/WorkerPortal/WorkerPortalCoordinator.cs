using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Application-facing SQL coordination facade combining sp_getapplock hierarchy ordering,
/// EF Core persistence prior to CommitAsync, and clean rollback on concurrency or DB failures.
/// </summary>
internal sealed class WorkerPortalCoordinator(
    WorkerPortalLockCoordinator lockCoordinator,
    ApplicationDbContext context,
    IWorkerPortalDeferredEffectsBuffer? deferredEffectsBuffer = null,
    ILogger<WorkerPortalCoordinator>? logger = null) : IWorkerPortalCoordinator
{
    public async Task<Result<T>> ExecuteAsync<T>(
        IReadOnlyList<WorkerPortalLockRequest> locks,
        Func<CancellationToken, Task<Result<T>>> action,
        CancellationToken ct = default)
    {
        try
        {
            var coordinationResult = await lockCoordinator.ExecuteAsync(
                locks,
                async innerCt =>
                {
                    try
                    {
                        var actionResult = await action(innerCt);
                        if (actionResult.IsFailure)
                        {
                            context.ChangeTracker.Clear();
                            deferredEffectsBuffer?.Clear();
                            return actionResult;
                        }

                        context.ChangeTracker.DetectChanges();

                        foreach (var entry in context.ChangeTracker.Entries<CareTaskWorker>()
                            .Where(e => e.State == EntityState.Modified)
                            .ToList())
                        {
                            if (!await context.Set<CareTaskWorker>()
                                .AsNoTracking()
                                .AnyAsync(x => x.Id == entry.Entity.Id, innerCt))
                            {
                                entry.State = EntityState.Added;
                            }
                        }

                        foreach (var entry in context.ChangeTracker.Entries<ProgressUpdate>()
                            .Where(e => e.State == EntityState.Modified)
                            .ToList())
                        {
                            if (!await context.Set<ProgressUpdate>()
                                .AsNoTracking()
                                .AnyAsync(x => x.Id == entry.Entity.Id, innerCt))
                            {
                                entry.State = EntityState.Added;
                            }
                        }

                        await context.SaveChangesAsync(innerCt);
                        return actionResult;
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        context.ChangeTracker.Clear();
                        deferredEffectsBuffer?.Clear();
                        return Result.Failure<T>(CommonErrors.ConcurrencyConflict);
                    }
                    catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
                    {
                        context.ChangeTracker.Clear();
                        deferredEffectsBuffer?.Clear();
                        return Result.Failure<T>(ResolveUniqueConstraintError(ex));
                    }
                },
                ct);

            if (coordinationResult.IsFailure)
            {
                context.ChangeTracker.Clear();
                deferredEffectsBuffer?.Clear();
                return coordinationResult;
            }

            if (deferredEffectsBuffer is not null)
            {
                foreach (var callback in deferredEffectsBuffer.Drain())
                {
                    try
                    {
                        await callback(ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger?.LogWarning(ex, "Deferred post-commit effect failed after SQL commit confirmation.");
                    }
                }
            }

            return coordinationResult;
        }
        catch
        {
            context.ChangeTracker.Clear();
            deferredEffectsBuffer?.Clear();
            throw;
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
        => exception.InnerException is SqlException { Number: 2601 or 2627 };

    private static Error ResolveUniqueConstraintError(DbUpdateException exception)
    {
        if (exception.InnerException is SqlException sqlEx
            && (sqlEx.Message.Contains("UQ_Worker_Orchard_Phone", StringComparison.OrdinalIgnoreCase)
                || sqlEx.Message.Contains("UQ_Workers_Orchard_Phone", StringComparison.OrdinalIgnoreCase)))
        {
            return WorkerErrors.DuplicatePhoneInOrchard;
        }

        return CommonErrors.ConcurrencyConflict;
    }
}
