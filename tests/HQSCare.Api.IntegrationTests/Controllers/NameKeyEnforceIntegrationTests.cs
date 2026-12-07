using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using HQSCare.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed partial class NameKeyEnforceIntegrationTests
{
    private const string Baseline = "20261203040419_AddInputCampaignRegistrationDetails";
    private static readonly string[] ExpectedMigrations =
    [
        Baseline,
        "20261204185103_ExpandNormalizedNameKeys",
        "20261205003004_AddHybridDeleteAndOrchardLayoutVersions",
        "20261205041027_AddCooperativeVietGapProtocolGovernance",
        "20261205091906_AddOutputContractClosure",
        "20261205104617_AddSupplyRequestChanges",
        "20261205122720_AddVietGapPhiEvidence",
        "20261205123141_MergeStructuredPurchasePackageAfterDevelop",
        "20261205141700_RestrictVerifiedCareOccurrenceDeletion",
        "20261205161755_MergeStructuredPurchasePackageAfterDevelopFe02",
        "20261205180735_AddDeliveryLotChanges",
        "20261205182801_AddCommitmentChangedNotification",
        "20261205185035_AddContractAmendments",
        "20261206104500_AddCareTaskPendingScheduling",
        "20261207082625_MergeVietGapGovernanceAfterDevelop",
    ];
    private static readonly string[] ExpectedIndexes =
    [
        "UX_MemberOrchards_NormalizedNameKey:NormalizedNameKey",
        "UX_Zones_MemberOrchardId_NormalizedNameKey:MemberOrchardId,NormalizedNameKey",
        "UX_PlantingRows_ZoneId_NormalizedNameKey:ZoneId,NormalizedNameKey",
        "UX_FruitTypes_NormalizedNameKey:NormalizedNameKey",
        "UX_Varieties_FruitTypeId_NormalizedNameKey:FruitTypeId,NormalizedNameKey",
    ];

    private const string CanonicalRuntime = "CanonicalLookupRuntime";

    [SetUp]
    public void RequireDisposableHarness()
    {
#if NAME_KEY_DROP
        if (TestContext.CurrentContext.Test.Properties["Category"].Contains(CanonicalRuntime))
        {
            return;
        }
#endif
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_ISOLATED_NAME_KEY_ENFORCE") != "1")
        {
            Assert.Ignore("This fixture requires the verified disposable SQL harness.");
        }
#if NAME_KEY_DROP
        Assert.Fail("The Bridge and Enforce SQL tests require a separate non-Drop test process.");
#endif
    }

    [Test]
    public async Task BridgeInitializer_WhenMigrationsAreDiscovered_AppliesThemAndKeepsNameKeysNullable()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = OpenContext();
        Assert.That(db.Database.GetMigrations().SkipWhile(id => id != Baseline), Is.EqualTo(ExpectedMigrations));
        var initializer = new ApplicationDbContextInitialiser(db, new PasswordHasher(), Options.Create(new SeedAdminOptions()),
            NullLogger<ApplicationDbContextInitialiser>.Instance);
        await initializer.InitialiseAsync(ct);
        Assert.That(await db.Database.GetPendingMigrationsAsync(ct), Is.Empty);
        Assert.That(await NullableKeyCountAsync(db, ct), Is.EqualTo(5));
        Assert.That(await ReadUniqueNameIndexesAsync(db, ct), Is.Empty);
        Assert.That(await FruitDisplayIndexIsUniqueAsync(db, ct), Is.True);
    }

    [Test]
    public async Task Enforce_WithEachReconciliationBlocker_LeavesBridgeSchemaAndDataUnchanged()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = OpenContext();
        var suffix = Guid.NewGuid();
        var collisionA = $"Gate {suffix:N}";
        var collisionB = $"GATE  {suffix:N}";
        var missing = await AddFruitAsync(db, $"Missing {suffix:N}", ct);
        var stale = await AddFruitAsync(db, $"Stale {suffix:N}", ct);
        var invalid = await AddFruitAsync(db, $"Invalid {suffix:N}", ct);
        var empty = await AddFruitAsync(db, $"Empty {suffix:N}", ct);
        var first = await AddFruitAsync(db, collisionA, ct);
        var second = await AddFruitAsync(db, collisionB, ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.FruitTypes SET NormalizedNameKey = NULL WHERE Id = {missing};
                UPDATE dbo.FruitTypes SET NormalizedNameKey = 0x410001 WHERE Id = {stale};
                UPDATE dbo.FruitTypes SET Name = NCHAR(65534) + N'Invalid' WHERE Id = {invalid};
                UPDATE dbo.FruitTypes SET Name = NCHAR(8195) + NCHAR(160) WHERE Id = {empty};
                """, ct);
            var before = await ReadFruitSnapshotAsync(db, ct);
            var result = await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct);
            var scan = result.Scans.Single(table => table.Table == NameKeyTable.FruitTypes);
            Assert.Multiple(() =>
            {
                Assert.That(result.Applied, Is.False);
                Assert.That(scan, Is.EqualTo(new NameKeyScan(NameKeyTable.FruitTypes, before.LongLength, 1, 1, 1, 1, 1)));
            });
            Assert.That(await ReadFruitSnapshotAsync(db, ct), Is.EqualTo(before));
            Assert.That(await NullableKeyCountAsync(db, ct), Is.EqualTo(5));
            Assert.That(await ReadUniqueNameIndexesAsync(db, ct), Is.Empty);
            Assert.That(await FruitDisplayIndexIsUniqueAsync(db, ct), Is.True);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.FruitTypes WHERE Id IN ({missing}, {stale}, {invalid}, {empty}, {first}, {second});", CancellationToken.None);
        }
    }

    [Test]
    public async Task Enforce_WithCleanData_HoldsFenceThroughDdlAndCommitsOrRollsBackAtomically()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = OpenContext();
        var name = $"Original {Guid.NewGuid():N}";
        var id = await AddFruitAsync(db, name, ct);
        await using var writer = OpenContext();
        var renamed = $"Updated {Guid.NewGuid():N}";
        var before = await ReadFruitSnapshotAsync(db, ct);
        var legacyIndexes = await ReadLegacyCodeIndexesAsync(db, ct);
        Assert.That(legacyIndexes, Has.Length.EqualTo(5));
        try
        {
            var fault = Assert.ThrowsAsync<InjectedDdlFailure>(async () => await IsolatedNameKeyEnforce.TryApplyAsync(db, async () =>
            {
                await AssertTargetSchemaAsync(db, ct);
                AssertWriterBlocked(writer, id, renamed, ct);
                throw new InjectedDdlFailure();
            }, ct));
            Assert.That(fault, Is.Not.Null);
            Assert.That(await NullableKeyCountAsync(db, ct), Is.EqualTo(5));
            Assert.That(await ReadUniqueNameIndexesAsync(db, ct), Is.Empty);
            Assert.That(await FruitDisplayIndexIsUniqueAsync(db, ct), Is.True);
            Assert.That(await ReadFruitSnapshotAsync(db, ct), Is.EqualTo(before));

            var applied = await IsolatedNameKeyEnforce.TryApplyAsync(db, async () =>
            {
                await AssertTargetSchemaAsync(db, ct);
                AssertWriterBlocked(writer, id, renamed, ct);
            }, ct);
            Assert.That(applied.Applied, Is.True, "Clean data must reach the DDL and commit.");
            Assert.That(applied.Scans.Select(s => s.Table), Is.EquivalentTo(Enum.GetValues<NameKeyTable>()));
            await AssertTargetSchemaAsync(writer, ct);
            Assert.That(await ReadLegacyCodeIndexesAsync(writer, ct), Is.EqualTo(legacyIndexes));
            Assert.That(await ReadFruitSnapshotAsync(writer, ct), Is.EqualTo(before));
            Assert.That(await RenameAsync(writer, id, renamed, ct), Is.EqualTo(1));
        }
        finally
        {
            if (await NullableKeyCountAsync(db, CancellationToken.None) == 0)
            {
                Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
            }
        }
    }

    [Test]
    public async Task Rollback_WithDisplayCollationCollision_BlocksRestoreAndKeepsV1WriterCompatible()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = OpenContext();
        var suffix = Guid.NewGuid();
        var originalName = $"Display {suffix:N}";
        var originalId = await AddFruitAsync(db, originalName, ct);
        var displayEquivalent = await FindDisplayEquivalentAsync(db, suffix, ct);
        Guid? extraId = null;
        try
        {
            Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True, "The rollback controls require the enforced schema.");
            var legacyCode = $"OLD-{suffix:N}"[..20];
            var legacyInsert = Assert.ThrowsAsync<SqlException>(async () => await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.FruitTypes(Id, Code, Name) VALUES ({Guid.NewGuid()}, {legacyCode}, {displayEquivalent});
                """, ct));
            Assert.That(legacyInsert?.Number, Is.EqualTo(515));

            // This is the tracked writer in the current Bridge binary, not a qualified deployment package.
            extraId = await AddFruitAsync(db, displayEquivalent, ct);
            var fruit = await db.FruitTypes.SingleAsync(row => row.Id == extraId, ct);
            var renamed = $"{displayEquivalent} updated";
            fruit.Update(renamed, null);
            await db.SaveChangesAsync(ct);
            var key = await db.Database.SqlQuery<byte[]>($"SELECT NormalizedNameKey AS [Value] FROM dbo.FruitTypes WHERE Id = {extraId}").SingleAsync(ct);
            Assert.That(key, Is.EqualTo(NormalizedNameKey.Encode(renamed)));
            fruit.Update(displayEquivalent, null);
            await db.SaveChangesAsync(ct);
            var before = await ReadFruitSnapshotAsync(db, ct);
            Assert.That(await MatchesDisplayNameAsync(db, originalName, ct), Is.EqualTo(2));
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, ct), Is.False);
            await AssertTargetSchemaAsync(db, ct);
            Assert.That(await ReadFruitSnapshotAsync(db, ct), Is.EqualTo(before));
        }
        finally
        {
            if (extraId is Guid id)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.FruitTypes WHERE Id = {id};", CancellationToken.None);
            }
            if (await NullableKeyCountAsync(db, CancellationToken.None) == 0)
            {
                Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
                Assert.That(await NullableKeyCountAsync(db, CancellationToken.None), Is.EqualTo(5));
                Assert.That(await FruitDisplayIndexIsUniqueAsync(db, CancellationToken.None), Is.True);
                Assert.That(await ReadUniqueNameIndexesAsync(db, CancellationToken.None), Is.Empty);
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.FruitTypes WHERE Id = {originalId};", CancellationToken.None);
        }
    }

    private static void AssertWriterBlocked(ApplicationDbContext writer, Guid id, string name, CancellationToken ct)
    {
        var error = Assert.ThrowsAsync<SqlException>(async () => await RenameAsync(writer, id, name, ct));
        Assert.That(error?.Number, Is.EqualTo(1222), "An independent writer must be blocked while DDL is uncommitted.");
    }

    private static async Task<int> RenameAsync(ApplicationDbContext db, Guid id, string name, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            // Set the timeout before SQL compiles the update and requests its schema-stability lock.
            await db.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 750;", ct);
            return await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.FruitTypes SET Name = {name}, NormalizedNameKey = {NormalizedNameKey.Encode(name)} WHERE Id = {id};
                """, ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static ApplicationDbContext OpenContext()
    {
        var connection = CustomWebApplicationFactory.GetIntegrationConnectionString();
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connection);
        return new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection, options => options.UseNetTopologySuite()).Options);
    }

    private static async Task<Guid> AddFruitAsync(ApplicationDbContext db, string name, CancellationToken ct)
    {
        var fruit = FruitType.Create(name);
        await db.AddAsync(fruit, ct);
        db.Entry(fruit).Property<string>("Code").CurrentValue = $"EK-{Guid.NewGuid():N}"[..20];
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return fruit.Id;
    }

    private static async Task<string> FindDisplayEquivalentAsync(ApplicationDbContext db, Guid suffix, CancellationToken ct)
    {
        var key = NormalizedNameKey.Encode($"Display {suffix:N}");
        string[] alternatives = [$"Dis​play {suffix:N}", $"Dis­play {suffix:N}", $"Ｄisplay {suffix:N}", $"Dİsplay {suffix:N}", $"Dísplay {suffix:N}"];
        foreach (var candidate in alternatives)
        {
            if (!key.AsSpan().SequenceEqual(NormalizedNameKey.Encode(candidate)) && await MatchesDisplayNameAsync(db, candidate, ct) == 1)
            {
                return candidate;
            }
        }
        throw new AssertionException("No distinct V1 candidate compared equal under the existing display collation.");
    }

    private static Task<int> MatchesDisplayNameAsync(ApplicationDbContext db, string name, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM dbo.FruitTypes WHERE Name = {name}").SingleAsync(ct);

    private static Task<int> NullableKeyCountAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.columns WHERE name = 'NormalizedNameKey' AND is_nullable = 1").SingleAsync(ct);

    private static Task<bool> FruitDisplayIndexIsUniqueAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<bool>("SELECT is_unique AS [Value] FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.FruitTypes') AND name = 'IX_FruitTypes_Name'").SingleAsync(ct);

    private static Task<string[]> ReadLegacyCodeIndexesAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<string>("""
            SELECT name AS [Value] FROM sys.indexes WHERE is_unique = 1 AND
              name IN ('IX_MemberOrchards_OrchardCode','IX_Zones_MemberOrchardId_ZoneCode','IX_PlantingRows_ZoneId_RowCode',
                       'IX_FruitTypes_Code','UQ_Varieties_FruitType_Code')
            """).OrderBy(name => name).ToArrayAsync(ct);

    private static Task<string[]> ReadUniqueNameIndexesAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<string>("""
            SELECT CONCAT(i.name, ':', STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal)) AS [Value]
            FROM sys.indexes i INNER JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            INNER JOIN sys.columns c ON c.object_id = i.object_id AND c.column_id = ic.column_id
            WHERE i.is_unique = 1 AND i.has_filter = 0 AND i.type = 2 AND i.is_disabled = 0 AND ic.key_ordinal > 0
              AND i.name LIKE 'UX[_]%[_]NormalizedNameKey'
            GROUP BY i.object_id, i.name
            """).ToArrayAsync(ct);

    private static Task<string[]> ReadFruitSnapshotAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<string>("""
            SELECT CONCAT(Id, ':', Name, ':', Code, ':', CONVERT(varchar(max), NormalizedNameKey, 2), ':', CONVERT(varchar(16), RowVersion, 2)) AS [Value]
            FROM dbo.FruitTypes
            """).OrderBy(row => row).ToArrayAsync(ct);

    private static async Task AssertTargetSchemaAsync(ApplicationDbContext db, CancellationToken ct)
    {
        Assert.That(await NullableKeyCountAsync(db, ct), Is.Zero);
        Assert.That(await ReadUniqueNameIndexesAsync(db, ct), Is.EquivalentTo(ExpectedIndexes));
        Assert.That(await FruitDisplayIndexIsUniqueAsync(db, ct), Is.False);
    }

    private sealed class InjectedDdlFailure : Exception;
}

internal static class IsolatedNameKeyEnforce
{
    internal static async Task<(bool Applied, IReadOnlyList<NameKeyScan> Scans)> TryApplyAsync(
        ApplicationDbContext db, Func<Task>? beforeCommit, CancellationToken ct)
    {
        RequireDisposableDatabase(db);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockCatalogsAsync(db, ct);
        var scans = await new NameKeyBackfill(db).ReconcileAsync(2, ct);
        if (scans.Any(scan => scan.Missing != 0 || scan.Stale != 0 || scan.Invalid != 0 || scan.Empty != 0 || scan.CollisionGroups != 0))
        {
            await transaction.RollbackAsync(ct);
            return (false, scans);
        }

        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE dbo.MemberOrchards ALTER COLUMN NormalizedNameKey varbinary(1683) NOT NULL;
            ALTER TABLE dbo.Zones ALTER COLUMN NormalizedNameKey varbinary(1683) NOT NULL;
            ALTER TABLE dbo.PlantingRows ALTER COLUMN NormalizedNameKey varbinary(1683) NOT NULL;
            ALTER TABLE dbo.FruitTypes ALTER COLUMN NormalizedNameKey varbinary(1683) NOT NULL;
            ALTER TABLE dbo.Varieties ALTER COLUMN NormalizedNameKey varbinary(1683) NOT NULL;
            CREATE UNIQUE NONCLUSTERED INDEX UX_MemberOrchards_NormalizedNameKey ON dbo.MemberOrchards(NormalizedNameKey);
            CREATE UNIQUE NONCLUSTERED INDEX UX_Zones_MemberOrchardId_NormalizedNameKey ON dbo.Zones(MemberOrchardId, NormalizedNameKey);
            CREATE UNIQUE NONCLUSTERED INDEX UX_PlantingRows_ZoneId_NormalizedNameKey ON dbo.PlantingRows(ZoneId, NormalizedNameKey);
            CREATE UNIQUE NONCLUSTERED INDEX UX_FruitTypes_NormalizedNameKey ON dbo.FruitTypes(NormalizedNameKey);
            CREATE UNIQUE NONCLUSTERED INDEX UX_Varieties_FruitTypeId_NormalizedNameKey ON dbo.Varieties(FruitTypeId, NormalizedNameKey);
            DROP INDEX IX_FruitTypes_Name ON dbo.FruitTypes;
            CREATE NONCLUSTERED INDEX IX_FruitTypes_Name ON dbo.FruitTypes(Name);
            """, ct);
        if (beforeCommit is not null) { await beforeCommit(); }
        await transaction.CommitAsync(ct);
        return (true, scans);
    }

    internal static async Task<bool> TryRestoreBridgeSchemaAsync(ApplicationDbContext db, CancellationToken ct)
    {
        RequireDisposableDatabase(db);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockCatalogsAsync(db, ct);
        if (await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*) AS [Value]
            FROM (SELECT Name FROM dbo.FruitTypes GROUP BY Name HAVING COUNT_BIG(*) > 1) AS DisplayCollisions
            """).SingleAsync(ct) != 0)
        {
            await transaction.RollbackAsync(ct);
            return false;
        }

        // Restore the display guarantee first. A failure leaves all target protections intact.
        await db.Database.ExecuteSqlRawAsync("""
            DROP INDEX IX_FruitTypes_Name ON dbo.FruitTypes;
            CREATE UNIQUE NONCLUSTERED INDEX IX_FruitTypes_Name ON dbo.FruitTypes(Name);
            DROP INDEX UX_MemberOrchards_NormalizedNameKey ON dbo.MemberOrchards;
            DROP INDEX UX_Zones_MemberOrchardId_NormalizedNameKey ON dbo.Zones;
            DROP INDEX UX_PlantingRows_ZoneId_NormalizedNameKey ON dbo.PlantingRows;
            DROP INDEX UX_FruitTypes_NormalizedNameKey ON dbo.FruitTypes;
            DROP INDEX UX_Varieties_FruitTypeId_NormalizedNameKey ON dbo.Varieties;
            ALTER TABLE dbo.MemberOrchards ALTER COLUMN NormalizedNameKey varbinary(1683) NULL;
            ALTER TABLE dbo.Zones ALTER COLUMN NormalizedNameKey varbinary(1683) NULL;
            ALTER TABLE dbo.PlantingRows ALTER COLUMN NormalizedNameKey varbinary(1683) NULL;
            ALTER TABLE dbo.FruitTypes ALTER COLUMN NormalizedNameKey varbinary(1683) NULL;
            ALTER TABLE dbo.Varieties ALTER COLUMN NormalizedNameKey varbinary(1683) NULL;
            """, ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private static Task<int> LockCatalogsAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("""
            DECLARE @rows bigint;
            SELECT @rows = COUNT_BIG(*) FROM dbo.MemberOrchards WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.Zones WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.PlantingRows WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.FruitTypes WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.Varieties WITH (TABLOCKX, HOLDLOCK);
            """, ct);

    private static void RequireDisposableDatabase(ApplicationDbContext db)
    {
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_ISOLATED_NAME_KEY_ENFORCE") != "1")
        {
            throw new InvalidOperationException("Enforce DDL is restricted to the disposable integration fixture.");
        }
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(db.Database.GetDbConnection().ConnectionString);
    }
}
