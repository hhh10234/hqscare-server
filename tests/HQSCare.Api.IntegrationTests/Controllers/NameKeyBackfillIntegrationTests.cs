using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class NameKeyBackfillIntegrationTests
{
    private const int BatchSize = 1;
    private static readonly byte[] StaleKey = [0x41, 0x00, 0x01];
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    [OneTimeSetUp]
    public void RequireDisposableHarness()
    {
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_ISOLATED_NAME_KEY_BACKFILL") != "1")
        {
            Assert.Ignore("This fixture requires the verified disposable SQL harness.");
        }
    }

    [Test]
    public async Task Backfill_WithMissingAndStaleKeys_RepairsEveryTableAndRereadsAfterRename()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = CreateContext();
        var missing = await SeedAsync(db, ct);
        var stale = await SeedAsync(db, ct);
        await SetLegacyKeysAsync(db, missing, null, ct);
        await SetLegacyKeysAsync(db, stale, StaleKey, ct);
        var before = await ReadRowsAsync(db, ct);
        var auditBefore = await ReadAuditAsync(db, ct);
        var affected = missing.AllIds.Concat(stale.AllIds).ToHashSet();
        Assert.That(before.Values.Count(row => affected.Contains(row.Id) && row.Key is null), Is.EqualTo(5));
        Assert.That(before.Values.Count(row => affected.Contains(row.Id) && row.Key is not null && row.Key.SequenceEqual(StaleKey)), Is.EqualTo(5));
        Assert.That(before[stale.Fruit].Details, Does.Contain("Inactive"));

        var backfill = new NameKeyBackfill(db);
        Assert.That(await backfill.RunAsync(BatchSize, ct), Is.EqualTo(new NameKeyRepair(10, 0, 0)), "Both legacy key states must be repaired in every table.");
        var repaired = await ReadRowsAsync(db, ct);
        Assert.That(repaired.Keys, Is.EquivalentTo(before.Keys));
        foreach (var row in before.Values)
        {
            var after = repaired[row.Id];
            Assert.That(after with { Key = row.Key, Version = row.Version }, Is.EqualTo(row), row.Table);
            if (affected.Contains(row.Id))
            {
                Assert.That(after.Key, Is.EqualTo(NormalizedNameKey.Encode(row.Name)), row.Table);
                Assert.That(after.Version, Is.Not.EqualTo(row.Version), row.Table);
            }
            else
            {
                Assert.That(after.Key, Is.EqualTo(row.Key), row.Table);
                Assert.That(after.Version, Is.EqualTo(row.Version), row.Table);
            }
        }

        var initialName = $"First legacy rename {Guid.NewGuid():N}";
        await LegacyRenameFruitAsync(db, stale.Fruit, initialName, ct);
        var oldRead = (await ReadRowsAsync(db, ct))[stale.Fruit];
        var latestName = $"Second legacy rename {Guid.NewGuid():N}";
        await using (var writer = CreateContext())
        {
            await LegacyRenameFruitAsync(writer, stale.Fruit, latestName, ct);
        }
        var renamed = (await ReadRowsAsync(db, ct))[stale.Fruit];
        Assert.That(await backfill.RepairAsync(NameKeyTable.FruitTypes, new(oldRead.Id, null, oldRead.Name, oldRead.Key, oldRead.Version), ct),
            Is.EqualTo(new NameKeyRepair(1, 1, 0)));
        var afterRepair = await ReadRowsAsync(db, ct);
        Assert.Multiple(() =>
        {
            var actual = afterRepair[stale.Fruit];
            Assert.That(actual with { Key = renamed.Key, Version = renamed.Version }, Is.EqualTo(renamed));
            Assert.That(actual.Key, Is.EqualTo(NormalizedNameKey.Encode(latestName)));
            Assert.That(actual.Version, Is.Not.EqualTo(renamed.Version));
        });

        Assert.That(await backfill.RunAsync(BatchSize, ct), Is.EqualTo(new NameKeyRepair(0, 0, 0)));
        AssertSameRows(await ReadRowsAsync(db, ct), afterRepair);
        Assert.That(await ReadAuditAsync(db, ct), Is.EqualTo(auditBefore));
    }

    [Test]
    public async Task Reconcile_WithLegacyNames_ClassifiesAllRowsAndCountsCollisionsByScope()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = CreateContext();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var first = await SeedAsync(db, ct);
        var second = await SeedAsync(db, ct);
        var third = await SeedAsync(db, ct);
        var suffix = Guid.NewGuid();
        var label = $"Backfill á {suffix:N}";
        var expanded = $"BACKFILL  Á {suffix:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.MemberOrchards SET OrchardName = {label}, NormalizedNameKey = NULL WHERE Id = {first.Orchard};
            UPDATE dbo.MemberOrchards SET OrchardName = {expanded}, NormalizedNameKey = {StaleKey} WHERE Id = {second.Orchard};
            UPDATE dbo.Zones SET ZoneName = {label}, NormalizedNameKey = NULL WHERE Id = {first.Zone};
            UPDATE dbo.Zones SET ZoneName = {expanded}, NormalizedNameKey = {StaleKey}, MemberOrchardId = {first.Orchard} WHERE Id = {second.Zone};
            UPDATE dbo.Zones SET ZoneName = {label}, NormalizedNameKey = NULL WHERE Id = {third.Zone};
            UPDATE dbo.PlantingRows SET RowName = {label}, NormalizedNameKey = NULL WHERE Id = {first.Row};
            UPDATE dbo.PlantingRows SET RowName = {expanded}, NormalizedNameKey = {StaleKey}, ZoneId = {first.Zone} WHERE Id = {second.Row};
            UPDATE dbo.PlantingRows SET RowName = {label}, NormalizedNameKey = NULL WHERE Id = {third.Row};
            UPDATE dbo.FruitTypes SET Name = {label}, NormalizedNameKey = NULL WHERE Id = {first.Fruit};
            UPDATE dbo.FruitTypes SET Name = {expanded}, NormalizedNameKey = {StaleKey} WHERE Id = {second.Fruit};
            UPDATE dbo.FruitTypes SET Name = NCHAR(65534) + N'Invalid', NormalizedNameKey = NULL WHERE Id = {third.Fruit};
            UPDATE dbo.Varieties SET Name = {label}, NormalizedNameKey = NULL WHERE Id = {first.Variety};
            UPDATE dbo.Varieties SET Name = {expanded}, NormalizedNameKey = {StaleKey}, FruitTypeId = {first.Fruit} WHERE Id = {second.Variety};
            UPDATE dbo.Varieties SET Name = {label}, NormalizedNameKey = NULL WHERE Id = {third.Variety};
            """, ct);
        var fourth = await SeedAsync(db, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.Varieties SET Name = NCHAR(8195) + NCHAR(160), NormalizedNameKey = {StaleKey} WHERE Id = {fourth.Variety};
            """, ct);
        var before = await ReadRowsAsync(db, ct);
        var audit = await ReadAuditAsync(db, ct);
        var scan = await new NameKeyBackfill(db).ReconcileAsync(BatchSize, ct);
        Assert.That(scan.Select(result => result.Table), Is.EquivalentTo(Enum.GetValues<NameKeyTable>()), "Scan must include all five tables.");
        var tables = scan.ToDictionary(result => result.Table);
        Assert.Multiple(() =>
        {
            AssertScan(tables[NameKeyTable.MemberOrchards], before.Values, 1, 1, 0, 0);
            AssertScan(tables[NameKeyTable.Zones], before.Values, 2, 1, 0, 0);
            AssertScan(tables[NameKeyTable.PlantingRows], before.Values, 2, 1, 0, 0);
            AssertScan(tables[NameKeyTable.FruitTypes], before.Values, 1, 1, 1, 0);
            AssertScan(tables[NameKeyTable.Varieties], before.Values, 2, 1, 0, 1);
        });
        AssertSameRows(await ReadRowsAsync(db, ct), before);
        Assert.That(await ReadAuditAsync(db, ct), Is.EqualTo(audit));
        await tx.RollbackAsync(ct);
    }

    [Test]
    public async Task Reconcile_WithSimulatedDatabaseFence_BlocksWriterUntilFinalScanReleasesLocks()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = CreateContext();
        var seed = await SeedAsync(db, ct);
        var renamed = $"Fenced legacy rename {Guid.NewGuid():N}";
        await using var writer = CreateContext();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("""
            DECLARE @rows bigint;
            SELECT @rows = COUNT_BIG(*) FROM dbo.MemberOrchards WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.Zones WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.PlantingRows WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.FruitTypes WITH (TABLOCKX, HOLDLOCK);
            SELECT @rows = COUNT_BIG(*) FROM dbo.Varieties WITH (TABLOCKX, HOLDLOCK);
            """, ct);
        var before = await ReadRowsAsync(db, ct);
        var denied = Assert.ThrowsAsync<SqlException>(async () => await LegacyRenameFruitAsync(writer, seed.Fruit, renamed, ct));
        Assert.That(denied?.Number, Is.EqualTo(1222), "An independent connection must hit the SQL lock timeout.");
        var scan = await new NameKeyBackfill(db).ReconcileAsync(BatchSize, ct);
        Assert.That(scan.Select(result => result.Table), Is.EquivalentTo(Enum.GetValues<NameKeyTable>()), "Final scan must include all five tables while the fence is held.");
        foreach (var result in scan)
        {
            Assert.That(result, Is.EqualTo(new NameKeyScan(result.Table, before.Values.LongCount(row => row.Table == result.Table.ToString()), 0, 0, 0, 0, 0)));
        }
        AssertSameRows(await ReadRowsAsync(db, ct), before);
        var stillDenied = Assert.ThrowsAsync<SqlException>(async () => await LegacyRenameFruitAsync(writer, seed.Fruit, renamed, ct));
        Assert.That(stillDenied?.Number, Is.EqualTo(1222), "Final scan must not release the caller's write fence.");
        await tx.CommitAsync(ct);
        await LegacyRenameFruitAsync(writer, seed.Fruit, renamed, ct);
        var after = (await ReadRowsAsync(db, ct))[seed.Fruit];
        Assert.Multiple(() =>
        {
            Assert.That(after.Name, Is.EqualTo(renamed));
            Assert.That(after.Version, Is.Not.EqualTo(before[seed.Fruit].Version));
            Assert.That(after.Key, Is.EqualTo(before[seed.Fruit].Key));
        });
        // Leave the other fixture cases a clean baseline even when test order changes.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.FruitTypes SET NormalizedNameKey = {NormalizedNameKey.Encode(renamed)} WHERE Id = {seed.Fruit};
            """, ct);
    }

    private static ApplicationDbContext CreateContext()
    {
        var connection = CustomWebApplicationFactory.GetIntegrationConnectionString();
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connection);
        return new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection, options => options.UseNetTopologySuite()).Options);
    }

    private static async Task<Seed> SeedAsync(ApplicationDbContext db, CancellationToken ct)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var user = User.Create($"nk{suffix[..16]}", $"nk{suffix}@example.test", "TestOnlyHash", "Name Key Test");
        var polygon = GeometryFactory.CreatePolygon([new(105, 10), new(106, 10), new(106, 11), new(105, 11), new(105, 10)]);
        var orchard = MemberOrchard.Create($"Orchard {suffix}", "Address", ownerId: user.Id);
        orchard.UpdateBoundary(polygon);
        var zone = Zone.Create(orchard.Id, $"Zone {suffix}", polygon);
        var row = PlantingRow.Create(zone.Id, $"Row {suffix}", GeometryFactory.CreateLineString([new(105.1, 10.1), new(105.2, 10.2)]));
        var fruit = FruitType.Create($"Fruit {suffix}");
        Assert.That(fruit.Retire().IsSuccess, Is.True);
        var variety = Variety.Create(fruit.Id, $"Variety {suffix}");
        await db.AddRangeAsync([user, orchard, zone, row, fruit, variety], ct);
        var code = $"NK-{suffix[..16]}";
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = code;
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = code;
        db.Entry(row).Property<string>("RowCode").CurrentValue = code;
        db.Entry(fruit).Property<string>("Code").CurrentValue = code;
        db.Entry(variety).Property<string>("Code").CurrentValue = code;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return new(orchard.Id, zone.Id, row.Id, fruit.Id, variety.Id);
    }

    private static Task<int> SetLegacyKeysAsync(ApplicationDbContext db, Seed seed, byte[]? key, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.MemberOrchards SET NormalizedNameKey = CONVERT(varbinary(1683), {key}) WHERE Id = {seed.Orchard};
            UPDATE dbo.Zones SET NormalizedNameKey = CONVERT(varbinary(1683), {key}) WHERE Id = {seed.Zone};
            UPDATE dbo.PlantingRows SET NormalizedNameKey = CONVERT(varbinary(1683), {key}) WHERE Id = {seed.Row};
            UPDATE dbo.FruitTypes SET NormalizedNameKey = CONVERT(varbinary(1683), {key}) WHERE Id = {seed.Fruit};
            UPDATE dbo.Varieties SET NormalizedNameKey = CONVERT(varbinary(1683), {key}) WHERE Id = {seed.Variety};
            """, ct);

    private static Task<int> LegacyRenameFruitAsync(ApplicationDbContext db, Guid id, string name, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            SET LOCK_TIMEOUT 750;
            UPDATE dbo.FruitTypes SET Name = {name} WHERE Id = {id};
            """, ct);

    private static Task<Dictionary<Guid, RowState>> ReadRowsAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<RowState>("""
            SELECT 'MemberOrchards' AS [Table], Id, OrchardName AS Name, OrchardCode AS Code, OwnerId AS ScopeId,
                CONCAT(Status, ':', Address, ':', Boundary.STSrid, ':', CONVERT(varchar(max), Boundary.STAsBinary(), 2)) AS Details,
                NormalizedNameKey AS [Key], RowVersion AS Version FROM dbo.MemberOrchards
            UNION ALL SELECT 'Zones', Id, ZoneName, ZoneCode, MemberOrchardId,
                CONCAT(ZonePolygon.STSrid, ':', CONVERT(varchar(max), ZonePolygon.STAsBinary(), 2)), NormalizedNameKey, RowVersion FROM dbo.Zones
            UNION ALL SELECT 'PlantingRows', Id, RowName, RowCode, ZoneId,
                CONCAT(RowLineGeometry.STSrid, ':', CONVERT(varchar(max), RowLineGeometry.STAsBinary(), 2)), NormalizedNameKey, RowVersion FROM dbo.PlantingRows
            UNION ALL SELECT 'FruitTypes', Id, Name, Code, NULL,
                CONCAT(Status, ':', Description), NormalizedNameKey, RowVersion FROM dbo.FruitTypes
            UNION ALL SELECT 'Varieties', Id, Name, Code, FruitTypeId,
                CONCAT(Status, ':', Description), NormalizedNameKey, RowVersion FROM dbo.Varieties
            """).ToDictionaryAsync(row => row.Id, ct);

    private static Task<Guid[]> ReadAuditAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<Guid>("SELECT Id AS [Value] FROM dbo.ChangeHistories").OrderBy(id => id).ToArrayAsync(ct);

    private static void AssertSameRows(Dictionary<Guid, RowState> actual, Dictionary<Guid, RowState> expected)
    {
        Assert.That(actual.Keys, Is.EquivalentTo(expected.Keys));
        foreach (var row in expected.Values)
        {
            Assert.That(actual[row.Id] with { Key = row.Key, Version = row.Version }, Is.EqualTo(row), row.Table);
            Assert.That(actual[row.Id].Key, Is.EqualTo(row.Key), row.Table);
            Assert.That(actual[row.Id].Version, Is.EqualTo(row.Version), row.Table);
        }
    }

    private static void AssertScan(NameKeyScan actual, IEnumerable<RowState> before, long missing, long stale, long invalid, long empty) =>
        Assert.That(actual, Is.EqualTo(new NameKeyScan(actual.Table, before.LongCount(row => row.Table == actual.Table.ToString()), missing, stale, invalid, empty, 1)), actual.Table.ToString());

    private sealed record Seed(Guid Orchard, Guid Zone, Guid Row, Guid Fruit, Guid Variety)
    {
        internal Guid[] AllIds => [Orchard, Zone, Row, Fruit, Variety];
    }

    private sealed record RowState(string Table, Guid Id, string Name, string Code, Guid? ScopeId, string Details, byte[]? Key, byte[] Version);
}
