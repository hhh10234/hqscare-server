using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using HQSCare.Application.Features.InputCoordination.Common;

namespace HQSCare.Infrastructure.Persistence;

internal sealed class UnitOfWork(
    ApplicationDbContext context,
    InputCoordinationOperationContext? coordination = null,
    CareTaskPhotoCompletionContext? photoCompletionContext = null,
    TimeProvider? timeProvider = null,
    ProductUnitTransaction? productUnits = null) : IUnitOfWork
{
    private readonly UnitOfWorkConflictResolver _conflicts = new(context);

    public async Task<Result> SaveChangesAsync(CancellationToken ct = default)
    {
        if (productUnits is not { IsActive: true })
        {
            return await SaveCoreAsync(ct);
        }

        try
        {
            productUnits.EnsureActive();
            var saved = await SaveCoreAsync(ct);
            if (saved.IsSuccess)
            {
                await productUnits.CommitOwnedAsync(ct);
            }

            return saved;
        }
        catch (Exception ex) when (productUnits.IsConflict(ex))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        finally
        {
            await productUnits.AbortAsync(CancellationToken.None);
        }
    }

    private async Task<Result> SaveCoreAsync(CancellationToken ct)
    {
        if (photoCompletionContext is { HasPendingCompletion: true })
        {
            var photoSave = new CareTaskPhotoCompletionSave(context, _conflicts, timeProvider);
            return await photoSave.ExecuteAsync(photoCompletionContext, ct);
        }

        var seasonEntry = context.ChangeTracker.Entries<CropSeason>()
            .FirstOrDefault(e => e.State == EntityState.Modified);

        if (seasonEntry is not null
            && !IsProtocolTransfer(seasonEntry)
            && context.ChangeTracker.Entries<SeasonalCarePlan>().Any(p => p.State == EntityState.Added && p.Entity.CropSeasonId == seasonEntry.Entity.Id)
            && context.ChangeTracker.Entries<CropSeasonStage>().Any(s => s.State == EntityState.Added && s.Entity.CropSeasonId == seasonEntry.Entity.Id))
        {
            return await ExecuteApplyCarePlanAtomicAsync(seasonEntry, ct);
        }

        if (seasonEntry is not null
            && context.ChangeTracker.Entries<StageReview>().Any(r => r.State == EntityState.Added))
        {
            return await ExecuteStageReviewAtomicAsync(seasonEntry, ct);
        }

        var activeStageLockTx = context.Database.CurrentTransaction is { } currentTx
            && StageLockTransactionTracker.IsActive(context, currentTx.TransactionId)
            ? currentTx
            : null;

        try
        {
            var correctionSeasonIds = GetPendingHarvestCorrectionSeasonIds();
            await using (var correctionScope = correctionSeasonIds.Length == 0
                ? null
                : await PublicationTransactionManager.BeginHarvestCorrectionScopeAsync(context, correctionSeasonIds, ct))
            {
                await context.SaveChangesAsync(ct);

                if (correctionScope is not null)
                {
                    await correctionScope.CommitAsync(ct);
                }
            }

            if (activeStageLockTx is not null)
            {
                await activeStageLockTx.CommitAsync(ct);
                StageLockTransactionTracker.Clear(context, activeStageLockTx.TransactionId);
                await activeStageLockTx.DisposeAsync();
            }

            context.PendingHarvestCorrections.Clear();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (coordination is { IsActive: true }
            && ex.InnerException is SqlException { Number: 1205 or 1222 })
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (UnitOfWorkConflictResolver.IsUniqueConstraintViolation(ex))
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            return Result.Failure(await _conflicts.ResolveUniqueConflictAsync(ex, ct));
        }
        catch (DbUpdateException ex) when (UnitOfWorkConflictResolver.IsInputProductDeleteReferenceViolation(ex))
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            return Result.Failure(InputProductErrors.InUse);
        }
        catch (DbUpdateException ex) when (UnitOfWorkConflictResolver.IsHarvestGradeDeleteReferenceViolation(ex))
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            return Result.Failure(HarvestGradeErrors.CannotDeleteReferenced);
        }
        catch
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            throw;
        }
    }

    // A transfer updates the baseline itself under the season publication lock. Save the new plan,
    // stages and decision with that update instead of running the isolated name-only touch.
    private bool IsProtocolTransfer(EntityEntry<CropSeason> season)
    {
        var baseline = season.Property(s => s.BaselineLifecycleId);
        return baseline.IsModified && baseline.OriginalValue != baseline.CurrentValue
            && context.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel == IsolationLevel.Serializable
            && context.ChangeTracker.Entries<SeasonOperation>().Any(e => e.State == EntityState.Added
                && e.Entity.CropSeasonId == season.Entity.Id && e.Entity.Kind == "execute")
            && context.ChangeTracker.Entries<SeasonalCarePlan>().Any(e => e.State == EntityState.Added
                && e.Entity.CropSeasonId == season.Entity.Id && e.Entity.VarietyLifecycleId == baseline.CurrentValue);
    }

    private Guid[] GetPendingHarvestCorrectionSeasonIds() => context.PendingHarvestCorrections.Count == 0
        ? []
        : context.ChangeTracker.Entries<HarvestRecord>()
            .Where(e => e.State == EntityState.Modified && context.PendingHarvestCorrections.Contains(e.Entity))
            .Select(e => e.Entity.CropSeasonId)
            .Distinct()
            .Order()
            .ToArray();

    private async Task<Result> ExecuteApplyCarePlanAtomicAsync(
        EntityEntry<CropSeason> seasonEntry,
        CancellationToken ct)
    {
        // The care-plan pipeline owns the locks acquired before validation and the final commit.
        var existingTx = context.Database.CurrentTransaction;
        if (existingTx is not null && context.CarePlanTransactionId != existingTx.TransactionId)
        {
            throw new InvalidOperationException(
                "ApplyCarePlan root-touch requires an isolated transaction, but an existing transaction was detected.");
        }

        if (System.Transactions.Transaction.Current is not null)
        {
            throw new InvalidOperationException(
                "ApplyCarePlan root-touch requires an isolated transaction, but an ambient TransactionScope was detected.");
        }

        // 2. Pre-DML rejection of unsupported root shape (fail-closed)
        var originallyModifiedPropertyNames = seasonEntry.Properties
            .Where(p => p.IsModified)
            .Select(p => p.Metadata.Name)
            .ToHashSet(StringComparer.Ordinal);

        var unsupportedProperties = originallyModifiedPropertyNames
            .Where(name => name != nameof(CropSeason.SeasonName))
            .ToList();

        if (unsupportedProperties.Count > 0)
        {
            throw new InvalidOperationException(
                $"ApplyCarePlan root-touch requires SeasonName-only mutation, but found unsupported modified properties: {string.Join(", ", unsupportedProperties)}");
        }

        // 3. Snapshot original state and token before touch
        var originalState = seasonEntry.State;
        var originalToken = (byte[])seasonEntry.Property(nameof(CropSeason.RowVersion)).OriginalValue!;
        var seasonId = seasonEntry.Entity.Id;
        var seasonName = seasonEntry.Entity.SeasonName;

        await using var ownedTx = existingTx is null ? await context.Database.BeginTransactionAsync(ct) : null;
        var tx = existingTx ?? ownedTx!;

        try
        {
            // 5. Execute parameterized root-first touch with OUTPUT INSERTED.RowVersion
            var connection = context.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync(ct);
            }

            await using var cmd = connection.CreateCommand();
            cmd.Transaction = tx.GetDbTransaction();
            cmd.CommandText = """
                DECLARE @UpdatedTokens TABLE (NewToken varbinary(8));

                UPDATE CropSeasons
                SET SeasonName = @SeasonName
                OUTPUT INSERTED.RowVersion INTO @UpdatedTokens
                WHERE Id = @SeasonId AND RowVersion = @OriginalToken;

                SELECT NewToken FROM @UpdatedTokens;
                """;

            var p1 = cmd.CreateParameter();
            p1.ParameterName = "@SeasonId";
            p1.Value = seasonId;
            cmd.Parameters.Add(p1);

            var p2 = cmd.CreateParameter();
            p2.ParameterName = "@SeasonName";
            p2.Value = seasonName;
            cmd.Parameters.Add(p2);

            var p3 = cmd.CreateParameter();
            p3.ParameterName = "@OriginalToken";
            p3.Value = originalToken;
            cmd.Parameters.Add(p3);

            var scalar = await cmd.ExecuteScalarAsync(ct);
            if (scalar is null or DBNull)
            {
                // Concurrency conflict: another transaction committed first and incremented RowVersion
                if (ownedTx is not null)
                {
                    await ownedTx.RollbackAsync(CancellationToken.None);
                }
                RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
                return Result.Failure(CommonErrors.ConcurrencyConflict);
            }

            var newToken = (byte[])scalar;

            // 6. Update EF Core tracker: set RowVersion to newToken and mark Unchanged so EF skips second UPDATE
            seasonEntry.Property(nameof(CropSeason.RowVersion)).CurrentValue = newToken;
            seasonEntry.Property(nameof(CropSeason.RowVersion)).OriginalValue = newToken;
            seasonEntry.State = EntityState.Unchanged;

            // 7. Execute EF Core SaveChangesAsync to insert child entities & change history
            await context.SaveChangesAsync(ct);

            // 8. Commit atomic transaction
            if (ownedTx is not null)
            {
                await ownedTx.CommitAsync(ct);
            }

            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (ownedTx is not null)
            {
                await UnitOfWorkTransactionCleanup.TryRollbackAsync(ownedTx);
            }
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (UnitOfWorkConflictResolver.IsUniqueConstraintViolation(ex))
        {
            if (ownedTx is not null)
            {
                await UnitOfWorkTransactionCleanup.TryRollbackAsync(ownedTx);
            }
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            return Result.Failure(await _conflicts.ResolveUniqueConflictAsync(ex, ct));
        }
        catch (Exception)
        {
            if (ownedTx is not null)
            {
                await UnitOfWorkTransactionCleanup.TryRollbackAsync(ownedTx);
            }
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            throw;
        }
    }

    private async Task<Result> ExecuteStageReviewAtomicAsync(
        EntityEntry<CropSeason> seasonEntry,
        CancellationToken ct)
    {
        if (System.Transactions.Transaction.Current is not null)
        {
            throw new InvalidOperationException(
                "StageReview root-touch requires an isolated transaction, but an ambient TransactionScope was detected.");
        }

        var existingTx = context.Database.CurrentTransaction;
        if (existingTx is not null && !StageLockTransactionTracker.IsActive(context, existingTx.TransactionId))
        {
            throw new InvalidOperationException(
                "StageReview root-touch requires either no ambient transaction or an active StageLockTransactionManager transaction.");
        }

        var originallyModifiedPropertyNames = seasonEntry.Properties
            .Where(p => p.IsModified)
            .Select(p => p.Metadata.Name)
            .ToHashSet(StringComparer.Ordinal);

        var unsupportedProperties = originallyModifiedPropertyNames
            .Where(name => name != nameof(CropSeason.SeasonName))
            .ToList();

        if (unsupportedProperties.Count > 0)
        {
            throw new InvalidOperationException(
                $"StageReview root-touch requires SeasonName-only mutation, but found unsupported modified properties: {string.Join(", ", unsupportedProperties)}");
        }

        var originalState = seasonEntry.State;
        var originalToken = (byte[])seasonEntry.Property(nameof(CropSeason.RowVersion)).OriginalValue!;
        var seasonId = seasonEntry.Entity.Id;

        var tx = existingTx ?? await context.Database.BeginTransactionAsync(ct);

        try
        {
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            await CleanupTransactionAsync(tx, rollback: false);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            await CleanupTransactionAsync(tx, rollback: true);
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (UnitOfWorkConflictResolver.IsUniqueConstraintViolation(ex))
        {
            await CleanupTransactionAsync(tx, rollback: true);
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);

            var persistedToken = await context.CropSeasons.AsNoTracking()
                .Where(s => s.Id == seasonId)
                .Select(s => s.RowVersion)
                .FirstOrDefaultAsync(ct);

            if (persistedToken is not null && !persistedToken.SequenceEqual(originalToken))
            {
                return Result.Failure(CommonErrors.ConcurrencyConflict);
            }

            return Result.Failure(await _conflicts.ResolveUniqueConflictAsync(ex, ct));
        }
        catch
        {
            await CleanupTransactionAsync(tx, rollback: true);
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            throw;
        }
    }

    private Task RollbackActiveStageLockAsync(IDbContextTransaction? activeStageLockTx) =>
        activeStageLockTx is null
            ? Task.CompletedTask
            : CleanupTransactionAsync(activeStageLockTx, rollback: true);

    private async Task CleanupTransactionAsync(IDbContextTransaction tx, bool rollback)
    {
        if (rollback)
        {
            await UnitOfWorkTransactionCleanup.TryRollbackAsync(tx);
        }

        StageLockTransactionTracker.Clear(context, tx.TransactionId);

        try
        {
            await tx.DisposeAsync();
        }
        catch
        {
            // Ignore disposal failure after cleanup.
        }
    }

    private static void RestoreTracker(
        EntityEntry<CropSeason> seasonEntry,
        EntityState originalState,
        byte[] originalToken,
        HashSet<string> originallyModifiedPropertyNames)
    {
        seasonEntry.Property(nameof(CropSeason.RowVersion)).CurrentValue = originalToken;
        seasonEntry.Property(nameof(CropSeason.RowVersion)).OriginalValue = originalToken;
        seasonEntry.State = originalState;
        foreach (var prop in seasonEntry.Properties)
        {
            prop.IsModified = originallyModifiedPropertyNames.Contains(prop.Metadata.Name);
        }
    }
}
