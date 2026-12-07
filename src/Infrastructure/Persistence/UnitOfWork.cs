using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence.Configurations;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence;

internal sealed class UnitOfWork(
    ApplicationDbContext context,
    InputCoordinationOperationContext? coordination = null,
    CareTaskPhotoCompletionContext? photoCompletionContext = null,
    TimeProvider? timeProvider = null) : IUnitOfWork
{
    private const int TaskCompletionAppLockTimeoutMs = 5000;

    // SQL Server quotes the constraint name with double quotes in error 547 (unlike the single-quoted index name of a
    // unique violation), so match the bare name.
    private static readonly string[] InputProductReferenceConstraints =
    [
        "FK_CampaignItems_InputProducts_InputProductId",
        "FK_InventoryItems_InputProducts_InputProductId",
    ];

    // The three foreign keys that reference HarvestGrades; a delete blocked by one of them means the grade became used after the handler checked it.
    private static readonly string[] HarvestGradeReferenceConstraints =
    [
        "FK_HarvestGradeQuantities_HarvestGrades_HarvestGradeId",
        "FK_RevenueTransactions_HarvestGrades_HarvestGradeId",
        "FK_SeasonProductionSummaryGrades_HarvestGrades_HarvestGradeId",
    ];

    public async Task<Result> SaveChangesAsync(CancellationToken ct = default)
    {
        if (photoCompletionContext is { HasPendingCompletion: true })
        {
            return await ExecutePhotoCompletionAtomicAsync(photoCompletionContext, ct);
        }

        var seasonEntry = context.ChangeTracker.Entries<CropSeason>()
            .FirstOrDefault(e => e.State == EntityState.Modified);

        if (seasonEntry is not null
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
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            return Result.Failure(await ResolveUniqueConflictAsync(ex, ct));
        }
        catch (DbUpdateException ex) when (IsInputProductDeleteReferenceViolation(ex))
        {
            await RollbackActiveStageLockAsync(activeStageLockTx);
            return Result.Failure(InputProductErrors.InUse);
        }
        catch (DbUpdateException ex) when (IsHarvestGradeDeleteReferenceViolation(ex))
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

    private Guid[] GetPendingHarvestCorrectionSeasonIds() => context.PendingHarvestCorrections.Count == 0
        ? []
        : context.ChangeTracker.Entries<HarvestRecord>()
            .Where(e => e.State == EntityState.Modified && context.PendingHarvestCorrections.Contains(e.Entity))
            .Select(e => e.Entity.CropSeasonId)
            .Distinct()
            .Order()
            .ToArray();

    // The delete handler checks IsInUseAsync first; this covers a campaign item or inventory item that references the
    // product between that check and the save. Only a DELETE of an InputProduct blocked by one of its two referencing
    // foreign keys qualifies; any other 547 (e.g. an INSERT pointing at a missing product) stays an exception.
    private static bool IsInputProductDeleteReferenceViolation(DbUpdateException ex)
    {
        if (ex.InnerException is not SqlException { Number: 547 } sqlEx)
        {
            return false;
        }

        var deletesInputProduct = ex.Entries.Any(e => e.Entity is InputProduct && e.State == EntityState.Deleted);
        return deletesInputProduct
            && InputProductReferenceConstraints.Any(name => sqlEx.Message.Contains(name, StringComparison.Ordinal));
    }

    // The delete handler checks IsUsedAsync first; this covers a quantity, revenue transaction, or season summary grade that references the grade between that check and the save.
    private static bool IsHarvestGradeDeleteReferenceViolation(DbUpdateException ex)
    {
        if (ex.InnerException is not SqlException { Number: 547 } sqlEx)
        {
            return false;
        }

        var deletesHarvestGrade = ex.Entries.Any(e => e.Entity is HarvestGrade && e.State == EntityState.Deleted);
        return deletesHarvestGrade
            && HarvestGradeReferenceConstraints.Any(name => sqlEx.Message.Contains(name, StringComparison.Ordinal));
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
            await SafeRollbackAsync(tx);
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            await SafeRollbackAsync(tx);
            RestoreTracker(seasonEntry, originalState, originalToken, originallyModifiedPropertyNames);
            return Result.Failure(await ResolveUniqueConflictAsync(ex, ct));
        }
        catch (Exception)
        {
            await SafeRollbackAsync(tx);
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
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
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

            return Result.Failure(await ResolveUniqueConflictAsync(ex, ct));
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
            await SafeRollbackAsync(tx);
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

    private async Task<Error> ResolveUniqueConflictAsync(DbUpdateException exception, CancellationToken ct)
    {
        var sqlException = (SqlException)exception.InnerException!;
        if (sqlException.Message.Contains(VerifiedCareOccurrenceConfiguration.ExpectedCareOccurrenceIndex, StringComparison.Ordinal)
            || sqlException.Message.Contains(CareTaskConfiguration.PlanGeneratedOccurrenceIndex, StringComparison.Ordinal))
        {
            return CommonErrors.ConcurrencyConflict;
        }

        if (sqlException.Message.Contains("'UX_OutputCommitments_ActivePair'", StringComparison.Ordinal))
        {
            return OutputCommitmentErrors.AlreadyCommitted;
        }
        if (sqlException.Message.Contains("'UX_OutputContracts_ContractCode'", StringComparison.Ordinal))
        {
            return OutputContractErrors.CodeAlreadyExists;
        }

#if !NAME_KEY_DROP
        if (sqlException.Message.Contains("'IX_FruitTypes_Code'", StringComparison.Ordinal))
        {
            var entry = exception.Entries.FirstOrDefault(e => e.Entity is FruitType);
            if (entry?.Entity is FruitType candidate && context.FruitTypeInsertsWithoutCodeDisclosure.Contains(candidate.Id))
            {
                return CommonErrors.UniqueConstraintViolation;
            }

            if (entry?.Property(LegacyCatalogCodeConfiguration.Code).CurrentValue is string code)
            {
                var name = await context.FruitTypes.AsNoTracking()
                    .Where(f => EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code) == code)
                    .Select(f => f.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return FruitTypeErrors.CodeAlreadyExists(code, name);
                }
            }
        }
#endif

        var nameConflict = await ResolveNormalizedNameConflictAsync(exception, sqlException, ct);
        if (nameConflict is not null)
        {
            return nameConflict;
        }

#if !NAME_KEY_DROP
        if (sqlException.Message.Contains("'IX_FruitTypes_Name'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<FruitType>().FirstOrDefault();
            if (candidate is not null)
            {
                var existingName = await context.FruitTypes.AsNoTracking()
                    .Where(f => f.Name == candidate.Name)
                    .Select(f => f.Name)
                    .FirstOrDefaultAsync(ct);
                if (existingName is not null)
                {
                    return FruitTypeErrors.NameAlreadyExists(existingName);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_MemberOrchards_OrchardCode'", StringComparison.Ordinal))
        {
            var entry = exception.Entries.FirstOrDefault(e => e.Entity is MemberOrchard);
            if (entry is not null && HasExplicitCode(entry, LegacyCatalogCodeConfiguration.OrchardCode, out var code))
            {
                var name = await context.MemberOrchards.AsNoTracking()
                    .Where(o => EF.Property<string>(o, LegacyCatalogCodeConfiguration.OrchardCode) == code)
                    .Select(o => o.OrchardName).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return MemberOrchardErrors.CodeAlreadyExists(code, name);
                }
            }
        }
#endif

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

#if !NAME_KEY_DROP
        if (sqlException.Message.Contains("'UQ_Varieties_FruitType_Code'", StringComparison.Ordinal))
        {
            var entry = exception.Entries.FirstOrDefault(e => e.Entity is Variety);
            if (entry?.Entity is Variety candidate &&
                entry.Property(LegacyCatalogCodeConfiguration.Code).CurrentValue is string code)
            {
                if (context.VarietyInsertsWithoutCodeDisclosure.Contains(candidate.Id))
                {
                    return CommonErrors.UniqueConstraintViolation;
                }

                var name = await context.Varieties.AsNoTracking()
                    .Where(v => v.FruitTypeId == candidate.FruitTypeId &&
                        EF.Property<string>(v, LegacyCatalogCodeConfiguration.Code) == code)
                    .Select(v => v.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return VarietyErrors.CodeAlreadyExists(code, name);
                }
            }
        }
#endif

        if (sqlException.Message.Contains("'UQ_InputProducts_Name_Manufacturer'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<InputProduct>().FirstOrDefault();
            if (candidate is not null)
            {
                var existing = await context.InputProducts.AsNoTracking()
                    .Where(p => p.Id != candidate.Id && p.ProductName == candidate.ProductName
                        && p.Manufacturer == candidate.Manufacturer)
                    .Select(p => new { p.ProductName, p.Manufacturer }).FirstOrDefaultAsync(ct);
                if (existing is not null)
                {
                    return InputProductErrors.NameAlreadyExists(existing.ProductName, existing.Manufacturer);
                }
            }
        }

        // The create/update handlers check the mapping first; this covers two writes that map the same product at once.
        if (sqlException.Message.Contains("'UQ_InventoryItem_Orchard_Product'", StringComparison.Ordinal))
        {
            return InventoryItemErrors.ProductAlreadyMapped;
        }

#if !NAME_KEY_DROP
        if (sqlException.Message.Contains("'IX_Zones_MemberOrchardId_ZoneCode'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<Zone>().FirstOrDefault();
            if (candidate is not null)
            {
                return ZoneErrors.ZoneCodeAlreadyExists;
            }
        }
#endif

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
            if (failingPlanEntry?.Entity is SeasonalCarePlan failingPlan
                && await HasConcurrentCarePlanConflictAsync(failingPlan.CropSeasonId, ct))
            {
                return CommonErrors.ConcurrencyConflict;
            }

            return CropSeasonErrors.CarePlanAlreadyApplied;
        }

        if (sqlException.Message.Contains("'IX_CropSeasonStages_CropSeasonId_StageOrder'", StringComparison.Ordinal)
            || sqlException.Message.Contains("'UQ_ActiveStage_Per_Season'", StringComparison.Ordinal))
        {
            var failingStageEntry = exception.Entries.FirstOrDefault(e => e.State == EntityState.Added && e.Entity is CropSeasonStage);
            if (failingStageEntry?.Entity is CropSeasonStage failingStage
                && await HasConcurrentCarePlanConflictAsync(failingStage.CropSeasonId, ct))
            {
                return CommonErrors.ConcurrencyConflict;
            }

            return CommonErrors.UniqueConstraintViolation;
        }

        if (sqlException.Message.Contains("'UQ_Plants_ActivePlant_Per_Position'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is Plant { ReplacesPlantId: null }))
        {
            return PlantErrors.ActivePlantAlreadyExistsAtPosition;
        }

        if (sqlException.Message.Contains("'UQ_Current_VarietyLifecycle_Variety'", StringComparison.Ordinal))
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

        if (sqlException.Message.Contains("'UQ_VarietyLifecycle_Variety_Version'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is VarietyLifecycle))
        {
            return CommonErrors.ConcurrencyConflict;
        }

        if (sqlException.Message.Contains("'UQ_ProtocolAdoptions_Lifecycle_Orchard'", StringComparison.Ordinal))
        {
            return CommonErrors.ConcurrencyConflict;
        }

        // The create/update handlers check the name first; this covers two writes that use the same name at once.
        if (sqlException.Message.Contains("'UQ_HarvestGrades_Orchard_Variety_Name'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is HarvestGrade))
        {
            return HarvestGradeErrors.DuplicateName;
        }

        if (sqlException.Message.Contains("'UX_OrchardLayoutVersions_MemberOrchardId_VersionNumber'", StringComparison.Ordinal))
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return CommonErrors.UniqueConstraintViolation;
    }

    private async Task<Error?> ResolveNormalizedNameConflictAsync(
        DbUpdateException exception, SqlException sqlException, CancellationToken ct)
    {
        foreach (var entry in exception.Entries)
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
            {
                continue;
            }

            switch (entry.Entity)
            {
                case MemberOrchard when MatchesIndex("UX_MemberOrchards_NormalizedNameKey"):
#if !NAME_KEY_DROP
                    if (HasExplicitCode(entry, LegacyCatalogCodeConfiguration.OrchardCode, out var orchardCode))
                    {
                        var name = await context.MemberOrchards.AsNoTracking()
                            .Where(o => EF.Property<string>(o, LegacyCatalogCodeConfiguration.OrchardCode) == orchardCode)
                            .Select(o => o.OrchardName).FirstOrDefaultAsync(ct);
                        if (name is not null)
                        {
                            return MemberOrchardErrors.CodeAlreadyExists(orchardCode, name);
                        }
                    }
#endif

                    return MemberOrchardErrors.NameAlreadyExists;

                case Zone zone when MatchesIndex("UX_Zones_MemberOrchardId_NormalizedNameKey"):
                    await RollbackSpatialNameConflictAsync();
#if !NAME_KEY_DROP
                    if (HasExplicitCode(entry, LegacyCatalogCodeConfiguration.ZoneCode, out var zoneCode) &&
                        await context.Zones.AnyAsync(z => z.MemberOrchardId == zone.MemberOrchardId &&
                            EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode) == zoneCode, ct))
                    {
                        return ZoneErrors.ZoneCodeAlreadyExists;
                    }
#endif

                    return ZoneErrors.NameAlreadyExists;

                case PlantingRow row when MatchesIndex("UX_PlantingRows_ZoneId_NormalizedNameKey"):
                    await RollbackSpatialNameConflictAsync();
#if !NAME_KEY_DROP
                    if (HasExplicitCode(entry, LegacyCatalogCodeConfiguration.RowCode, out var rowCode) &&
                        await context.PlantingRows.AnyAsync(r => r.ZoneId == row.ZoneId &&
                            EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode) == rowCode, ct))
                    {
                        return PlantingRowErrors.RowCodeAlreadyExists;
                    }
#endif

                    return PlantingRowErrors.NameAlreadyExists;

                case FruitType fruit when MatchesIndex("UX_FruitTypes_NormalizedNameKey"):
#if NAME_KEY_DROP
                    return await ResolveCatalogNameConflictAsync(context.FruitTypes.Where(f => f.Id != fruit.Id), fruit.Name,
                        f => f.Name, FruitTypeErrors.NameAlreadyExists, ct);
#else
                    var discloseFruitCode = !context.FruitTypeInsertsWithoutCodeDisclosure.Contains(fruit.Id);
                    return await ResolveCatalogNameConflictAsync(entry, context.FruitTypes.Where(f => f.Id != fruit.Id), fruit.Name,
                        f => f.Name,
                        discloseFruitCode, FruitTypeErrors.CodeAlreadyExists, FruitTypeErrors.NameAlreadyExists, ct);
#endif

                case Variety variety when MatchesIndex("UX_Varieties_FruitTypeId_NormalizedNameKey"):
#if NAME_KEY_DROP
                    return await ResolveCatalogNameConflictAsync(
                        context.Varieties.Where(v => v.FruitTypeId == variety.FruitTypeId && v.Id != variety.Id), variety.Name,
                        v => v.Name, VarietyErrors.NameAlreadyExists, ct);
#else
                    var discloseVarietyCode = !context.VarietyInsertsWithoutCodeDisclosure.Contains(variety.Id);
                    return await ResolveCatalogNameConflictAsync(entry,
                        context.Varieties.Where(v => v.FruitTypeId == variety.FruitTypeId && v.Id != variety.Id), variety.Name,
                        v => v.Name,
                        discloseVarietyCode, VarietyErrors.CodeAlreadyExists, VarietyErrors.NameAlreadyExists, ct);
#endif
            }
        }

        return null;

        bool MatchesIndex(string index) => sqlException.Message.Contains($"'{index}'", StringComparison.Ordinal);
    }

#if NAME_KEY_DROP
    private static async Task<Error> ResolveCatalogNameConflictAsync<TEntity>(IQueryable<TEntity> scope,
        string candidateName, Expression<Func<TEntity, string>> selectName,
        Func<string, Error> nameConflict, CancellationToken ct)
        where TEntity : class
    {
        var key = NormalizedNameKey.Encode(candidateName);
        var match = await scope.AsNoTracking().Where(item => EF.Property<byte[]>(item, "NormalizedNameKey") == key)
            .Select(selectName).FirstOrDefaultAsync(ct);
        return nameConflict(match ?? candidateName);
    }
#else
    private static async Task<Error> ResolveCatalogNameConflictAsync<TEntity>(EntityEntry entry, IQueryable<TEntity> scope,
        string candidateName, Expression<Func<TEntity, string>> selectName,
        bool discloseCode, Func<string, string, Error> codeConflict, Func<string, Error> nameConflict, CancellationToken ct)
        where TEntity : class
    {
        scope = scope.AsNoTracking();
        // SQL can report either index when both the submitted legacy code and name are taken.
        if (discloseCode && entry.State == EntityState.Added &&
            entry.Property(LegacyCatalogCodeConfiguration.Code).CurrentValue is string code)
        {
            var codeMatch = await scope.Where(item => EF.Property<string>(item, LegacyCatalogCodeConfiguration.Code) == code)
                .Select(selectName).FirstOrDefaultAsync(ct);
            if (codeMatch is not null)
            {
                return codeConflict(code, codeMatch);
            }
        }

        var key = NormalizedNameKey.Encode(candidateName);
        var match = await scope.Where(item => EF.Property<byte[]>(item, "NormalizedNameKey") == key)
            .Select(selectName).FirstOrDefaultAsync(ct);
        return nameConflict(match ?? candidateName);
    }

    private bool HasExplicitCode(EntityEntry entry, string propertyName, out string code)
    {
        if (entry.State == EntityState.Added && entry.Entity is BaseEntity entity &&
            context.CatalogInsertsWithExplicitCode.Contains(entity) && entry.Property(propertyName).CurrentValue is string value)
        {
            code = value;
            return true;
        }

        code = string.Empty;
        return false;
    }
#endif

    private async Task RollbackSpatialNameConflictAsync()
    {
        // With MARS, EF does not create a savepoint. End the spatial transaction before querying the winner.
        if (context.ActiveSpatialTransaction is { } scope)
        {
            await scope.RollbackAsync(CancellationToken.None);
        }
    }

    private async Task<bool> HasConcurrentCarePlanConflictAsync(Guid targetCropSeasonId, CancellationToken ct)
    {
        var seasonEntry = context.ChangeTracker.Entries<CropSeason>()
            .FirstOrDefault(e => e.State == EntityState.Modified
                && e.Entity.Id == targetCropSeasonId);

        if (seasonEntry is null
            || !context.ChangeTracker.Entries<SeasonalCarePlan>().Any(p => p.State == EntityState.Added && p.Entity.CropSeasonId == seasonEntry.Entity.Id)
            || !context.ChangeTracker.Entries<CropSeasonStage>().Any(s => s.State == EntityState.Added && s.Entity.CropSeasonId == seasonEntry.Entity.Id))
        {
            return false;
        }

        var originalToken = seasonEntry.Property(x => x.RowVersion).OriginalValue as byte[];
        if (originalToken is not { Length: > 0 })
        {
            return false;
        }

        var persistedToken = await context.CropSeasons.AsNoTracking()
            .Where(s => s.Id == seasonEntry.Entity.Id)
            .Select(s => s.RowVersion)
            .FirstOrDefaultAsync(ct);

        return persistedToken is not null && !persistedToken.SequenceEqual(originalToken);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is SqlException sqlEx)
        {
            return sqlEx.Number is 2601 or 2627;
        }

        return false;
    }

    private async Task<Result> ExecutePhotoCompletionAtomicAsync(
        CareTaskPhotoCompletionContext completionContext,
        CancellationToken ct)
    {
        var taskId = completionContext.TaskId;
        var ownerId = completionContext.OwnerId;
        var photoIds = completionContext.PhotoAttachmentIds.Distinct().ToList();
        completionContext.Clear();

        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Care task completion atomic CAS requires an isolated transaction, but an existing transaction was detected.");
        }

        if (System.Transactions.Transaction.Current is not null)
        {
            throw new InvalidOperationException(
                "Care task completion atomic CAS requires an isolated transaction, but an ambient TransactionScope was detected.");
        }

        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var lockResult = await AcquireTaskPhotoUploadAndSecurityLocksAsync(tx, taskId, ct);
            if (lockResult.IsFailure)
            {
                await SafeRollbackAsync(tx);
                return lockResult;
            }

            await context.SaveChangesAsync(ct);

            var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
            var affected = await context.TaskPhotoUploadReservations
                .Where(r => r.TaskId == taskId
                    && r.ActorType == ActorType.User
                    && r.WorkerSessionId == null
                    && r.CurrentUserOwnerId == ownerId
                    && r.AttachmentId.HasValue
                    && photoIds.Contains(r.AttachmentId.Value)
                    && r.Status == UploadReservationStatus.Committed
                    && r.ChargeState == ChargeAccountingState.Allocated
                    && r.PurgeClaimedAt == null)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(r => r.Status, UploadReservationStatus.Referenced)
                        .SetProperty(r => r.ReferencedAt, (DateTimeOffset?)now),
                    ct);

            if (affected != photoIds.Count)
            {
                await SafeRollbackAsync(tx);
                return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
            }

            await tx.CommitAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            await SafeRollbackAsync(tx);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            await SafeRollbackAsync(tx);
            return Result.Failure(await ResolveUniqueConflictAsync(ex, ct));
        }
        catch
        {
            await SafeRollbackAsync(tx);
            throw;
        }
    }

    private static async Task<Result> AcquireTaskPhotoUploadAndSecurityLocksAsync(
        IDbContextTransaction tx,
        Guid taskId,
        CancellationToken ct)
    {
        var uploadLock = await AcquireAppLockAsync(tx, $"CareTask_PhotoUpload_{taskId:N}", ct);
        if (uploadLock.IsFailure)
        {
            return uploadLock;
        }

        var workerPortalUploadLock = await AcquireAppLockAsync(tx, $"HQSCare:CareTask_PhotoUpload_{taskId:N}", ct);
        if (workerPortalUploadLock.IsFailure)
        {
            return workerPortalUploadLock;
        }

        return await AcquireAppLockAsync(tx, $"HQSCare:CareTask_Security_{taskId:N}", ct);
    }

    private static async Task<Result> AcquireAppLockAsync(
        IDbContextTransaction tx,
        string resourceName,
        CancellationToken ct)
    {
        var dbTransaction = tx.GetDbTransaction();
        var connection = dbTransaction.Connection;
        if (connection is null)
        {
            return Result.Failure(StorageErrors.LockFailed);
        }

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = dbTransaction;
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = 10;

        var resourceParam = command.CreateParameter();
        resourceParam.ParameterName = "@Resource";
        resourceParam.Value = resourceName;
        command.Parameters.Add(resourceParam);

        var lockModeParam = command.CreateParameter();
        lockModeParam.ParameterName = "@LockMode";
        lockModeParam.Value = "Exclusive";
        command.Parameters.Add(lockModeParam);

        var lockOwnerParam = command.CreateParameter();
        lockOwnerParam.ParameterName = "@LockOwner";
        lockOwnerParam.Value = "Transaction";
        command.Parameters.Add(lockOwnerParam);

        var lockTimeoutParam = command.CreateParameter();
        lockTimeoutParam.ParameterName = "@LockTimeout";
        lockTimeoutParam.Value = TaskCompletionAppLockTimeoutMs;
        command.Parameters.Add(lockTimeoutParam);

        var returnParam = command.CreateParameter();
        returnParam.ParameterName = "@ReturnValue";
        returnParam.Direction = ParameterDirection.ReturnValue;
        returnParam.DbType = DbType.Int32;
        command.Parameters.Add(returnParam);

        await command.ExecuteNonQueryAsync(ct);

        if (returnParam.Value is null or DBNull)
        {
            return Result.Failure(StorageErrors.LockFailed);
        }

        var returnCode = Convert.ToInt32(returnParam.Value, CultureInfo.InvariantCulture);
        if (returnCode >= 0)
        {
            return Result.Success();
        }

        return returnCode switch
        {
            -1 => Result.Failure(StorageErrors.LockTimeout),
            -2 => Result.Failure(StorageErrors.LockCancelled),
            -3 => Result.Failure(CommonErrors.ConcurrencyConflict),
            _ => Result.Failure(StorageErrors.LockFailed)
        };
    }

    private static async Task SafeRollbackAsync(IDbContextTransaction tx)
    {
        try
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
        catch
        {
        }
    }
}
