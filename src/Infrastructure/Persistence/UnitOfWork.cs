using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence;

internal sealed class UnitOfWork(ApplicationDbContext context) : IUnitOfWork
{
    public async Task<Result> SaveChangesAsync(CancellationToken ct = default)
    {
        var seasonEntry = context.ChangeTracker.Entries<CropSeason>()
            .FirstOrDefault(e => e.State == EntityState.Modified);

        if (seasonEntry is not null
            && context.ChangeTracker.Entries<SeasonalCarePlan>().Any(p => p.State == EntityState.Added && p.Entity.CropSeasonId == seasonEntry.Entity.Id)
            && context.ChangeTracker.Entries<CropSeasonStage>().Any(s => s.State == EntityState.Added && s.Entity.CropSeasonId == seasonEntry.Entity.Id))
        {
            return await ExecuteApplyCarePlanAtomicAsync(seasonEntry, ct);
        }

        try
        {
            await context.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            return Result.Failure(await ResolveUniqueConflictAsync(ex, ct));
        }
    }

    private async Task<Result> ExecuteApplyCarePlanAtomicAsync(
        EntityEntry<CropSeason> seasonEntry,
        CancellationToken ct)
    {
        // 1. Pre-DML rejection of external or ambient transactions
        if (context.Database.CurrentTransaction is not null)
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

        // 4. Begin owned atomic transaction
        await using var tx = await context.Database.BeginTransactionAsync(ct);

        try
        {
            // 5. Execute parameterized root-first touch with OUTPUT INSERTED.RowVersion
            var connection = context.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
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
                await tx.RollbackAsync(CancellationToken.None);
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
            await tx.CommitAsync(ct);

            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch
            {
            }

            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch
            {
            }

            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            return Result.Failure(await ResolveUniqueConflictAsync(ex, ct));
        }
        catch (Exception)
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch
            {
                // Preserve primary exception; do not let secondary rollback failure mask root cause
            }

            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            throw;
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

    private async Task<Error> ResolveUniqueConflictAsync(DbUpdateException exception, CancellationToken ct)
    {
        var sqlException = (SqlException)exception.InnerException!;
        if (sqlException.Message.Contains("'IX_FruitTypes_Code'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<FruitType>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.FruitTypes.AsNoTracking()
                    .Where(f => f.Code == candidate.Code).Select(f => f.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return FruitTypeErrors.CodeAlreadyExists(candidate.Code, name);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_FruitTypes_Name'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<FruitType>().FirstOrDefault();
            if (candidate is not null)
            {
                var existing = await context.FruitTypes.AsNoTracking()
                    .Where(f => f.Name == candidate.Name)
                    .Select(f => new { f.Name, f.Code }).FirstOrDefaultAsync(ct);
                if (existing is not null)
                {
                    return FruitTypeErrors.NameAlreadyExists(existing.Name, existing.Code);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_MemberOrchards_OrchardCode'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<MemberOrchard>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.MemberOrchards.AsNoTracking()
                    .Where(o => o.OrchardCode == candidate.OrchardCode)
                    .Select(o => o.OrchardName).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return MemberOrchardErrors.CodeAlreadyExists(candidate.OrchardCode, name);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_Units_Code'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<Unit>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.Units.AsNoTracking()
                    .Where(u => u.Code == candidate.Code).Select(u => u.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return UnitErrors.CodeAlreadyExists(candidate.Code, name);
                }
            }
        }

        if (sqlException.Message.Contains("'UQ_Varieties_FruitType_Code'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<Variety>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.Varieties.AsNoTracking()
                    .Where(v => v.FruitTypeId == candidate.FruitTypeId && v.Code == candidate.Code)
                    .Select(v => v.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return VarietyErrors.CodeAlreadyExists(candidate.Code, name);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_Zones_MemberOrchardId_ZoneCode'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<Zone>().FirstOrDefault();
            if (candidate is not null)
            {
                return ZoneErrors.ZoneCodeAlreadyExists;
            }
        }

        if (sqlException.Message.Contains("'UQ_SeasonProductionSummaries_CropSeason'", StringComparison.Ordinal))
        {
            return SeasonProductionSummaryErrors.AlreadyPublished;
        }

        if (sqlException.Message.Contains("'UQ_ActiveCropSeason_Zone_Variety'", StringComparison.Ordinal))
        {
            return CropSeasonErrors.ActiveSeasonAlreadyExists;
        }

        if (sqlException.Message.Contains("'UQ_SeasonalCarePlan_CropSeason'", StringComparison.Ordinal))
        {
            var failingPlanEntry = exception.Entries.FirstOrDefault(e => e.State == EntityState.Added && e.Entity is SeasonalCarePlan);
            if (failingPlanEntry?.Entity is SeasonalCarePlan failingPlan)
            {
                var seasonEntry = context.ChangeTracker.Entries<CropSeason>()
                    .FirstOrDefault(e => e.State == EntityState.Modified && e.Entity.Id == failingPlan.CropSeasonId);

                if (seasonEntry is not null
                    && context.ChangeTracker.Entries<SeasonalCarePlan>().Any(p => p.State == EntityState.Added && p.Entity.CropSeasonId == seasonEntry.Entity.Id)
                    && context.ChangeTracker.Entries<CropSeasonStage>().Any(s => s.State == EntityState.Added && s.Entity.CropSeasonId == seasonEntry.Entity.Id))
                {
                    var originalToken = seasonEntry.Property(x => x.RowVersion).OriginalValue as byte[];
                    if (originalToken is { Length: > 0 })
                    {
                        var persistedToken = await context.CropSeasons.AsNoTracking()
                            .Where(s => s.Id == seasonEntry.Entity.Id)
                            .Select(s => s.RowVersion)
                            .FirstOrDefaultAsync(ct);

                        if (persistedToken is not null && !persistedToken.SequenceEqual(originalToken))
                        {
                            return CommonErrors.ConcurrencyConflict;
                        }
                    }
                }
            }

            return CropSeasonErrors.CarePlanAlreadyApplied;
        }

        if (sqlException.Message.Contains("'IX_CropSeasonStages_CropSeasonId_StageOrder'", StringComparison.Ordinal)
            || sqlException.Message.Contains("'UQ_ActiveStage_Per_Season'", StringComparison.Ordinal))
        {
            var failingStageEntry = exception.Entries.FirstOrDefault(e => e.State == EntityState.Added && e.Entity is CropSeasonStage);
            if (failingStageEntry?.Entity is CropSeasonStage failingStage)
            {
                var seasonEntry = context.ChangeTracker.Entries<CropSeason>()
                    .FirstOrDefault(e => e.State == EntityState.Modified && e.Entity.Id == failingStage.CropSeasonId);

                if (seasonEntry is not null
                    && context.ChangeTracker.Entries<SeasonalCarePlan>().Any(p => p.State == EntityState.Added && p.Entity.CropSeasonId == seasonEntry.Entity.Id)
                    && context.ChangeTracker.Entries<CropSeasonStage>().Any(s => s.State == EntityState.Added && s.Entity.CropSeasonId == seasonEntry.Entity.Id))
                {
                    var originalToken = seasonEntry.Property(x => x.RowVersion).OriginalValue as byte[];
                    if (originalToken is { Length: > 0 })
                    {
                        var persistedToken = await context.CropSeasons.AsNoTracking()
                            .Where(s => s.Id == seasonEntry.Entity.Id)
                            .Select(s => s.RowVersion)
                            .FirstOrDefaultAsync(ct);

                        if (persistedToken is not null && !persistedToken.SequenceEqual(originalToken))
                        {
                            return CommonErrors.ConcurrencyConflict;
                        }
                    }
                }
            }

            return CommonErrors.UniqueConstraintViolation;
        }

        if (sqlException.Message.Contains("'UQ_Plants_ActivePlant_Per_Position'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is Plant))
        {
            return PlantErrors.ActivePlantAlreadyExistsAtPosition;
        }

        if (sqlException.Message.Contains("'UQ_Current_VarietyLifecycle_Orchard_Variety'", StringComparison.Ordinal))
        {
            var addedCandidate = exception.Entries
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity)
                .OfType<VarietyLifecycle>()
                .FirstOrDefault();

            if (addedCandidate is not null && addedCandidate.Version == 1)
            {
                return VarietyLifecycleErrors.ActiveLifecycleAlreadyExists;
            }

            return CommonErrors.ConcurrencyConflict;
        }

        if (sqlException.Message.Contains("'UQ_VarietyLifecycle_Orchard_Variety_Version'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is VarietyLifecycle))
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return CommonErrors.UniqueConstraintViolation;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is SqlException sqlEx)
        {
            return sqlEx.Number is 2601 or 2627;
        }

        return false;
    }
}
