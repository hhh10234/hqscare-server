using System.Data;
using System.Text.RegularExpressions;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

if (args is not ["--disposable-sql-host", var expectedHost, "--slot", var slot] ||
    !Regex.IsMatch(expectedHost, "^[a-f0-9]{12}$") || !Guid.TryParseExact(slot, "D", out var slotId) ||
    slotId == Guid.Empty || !OperatingSystem.IsLinux() || !File.Exists("/.dockerenv"))
{
    throw new InvalidOperationException("Drop requires the verified disposable SQL harness and its exclusive slot.");
}

var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
if (connection.DataSource != "localhost" || connection.InitialCatalog != "HQSCareDb_IntegrationTests" ||
    connection.FailoverPartner.Length != 0 || connection.AttachDBFilename.Length != 0)
{
    throw new InvalidOperationException("The Drop SQL connection does not match the disposable endpoint.");
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
var ct = cancellation.Token;
var options = new DbContextOptionsBuilder<ApplicationDbContext>()
    .UseSqlServer(connection.ConnectionString, sql => sql.UseNetTopologySuite());
await using var db = new ApplicationDbContext(options.Options);
await db.Database.OpenConnectionAsync(ct);
var isTarget = await db.Database.SqlQuery<int>($"""
    SELECT CASE WHEN CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) = {expectedHost}
        AND DB_NAME() = N'HQSCareDb_IntegrationTests'
        AND TRY_CONVERT(uniqueidentifier, (SELECT value FROM sys.extended_properties
            WHERE class = 0 AND name = N'CatalogCodeDropHarnessSlot')) = {slotId}
    THEN 1 ELSE 0 END AS [Value]
    """).SingleAsync(ct);
if (isTarget != 1)
{
    throw new InvalidOperationException("Drop SQL server, database or exclusive harness slot did not match.");
}

await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
await db.Database.ExecuteSqlRawAsync("""
    SET XACT_ABORT ON;
    SET LOCK_TIMEOUT 5000;
    DECLARE @lease int;
    EXEC @lease = sys.sp_getapplock @Resource = 'CatalogCodeDropV1', @LockMode = 'Exclusive',
        @LockOwner = 'Transaction', @LockTimeout = 0;
    IF @lease < 0 THROW 51100, 'Another Drop task owns the database slot.', 1;
    DECLARE @rows bigint;
    SELECT @rows = COUNT_BIG(*) FROM dbo.MemberOrchards WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.Zones WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.PlantingRows WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.FruitTypes WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.Varieties WITH (TABLOCKX, HOLDLOCK);
    """, ct);
if (await NameKeyReleaseSchema.HasDropReceiptTableAsync(db, ct))
{
    await NameKeyReleaseSchema.VerifyDroppedAsync(db, ct);
    await tx.CommitAsync(ct);
    await Console.Out.WriteLineAsync("CATALOG_CODE_DROP=NO_OP");
    return 0;
}

if (!await NameKeyReleaseSchema.IsEnforcedAsync(db, ct))
{
    throw new InvalidOperationException("Catalog code Drop requires the qualified Enforce baseline.");
}

var scans = await new NameKeyBackfill(db).ReconcileAsync(500, ct);
foreach (var scan in scans)
{
    await Console.Out.WriteLineAsync($"{scan.Table}: scanned={scan.Scanned} missing={scan.Missing} stale={scan.Stale} invalid={scan.Invalid} empty={scan.Empty} collisionGroups={scan.CollisionGroups}");
}
if (scans.Any(scan => scan.Missing != 0 || scan.Stale != 0 || scan.Invalid != 0 || scan.Empty != 0 || scan.CollisionGroups != 0))
{
    throw new InvalidOperationException("Catalog code Drop is blocked by inconsistent V1 keys.");
}

// Run the SQL shipped with this task, never application migration discovery.
var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "DropCatalogCodes.sql"), ct);
await db.Database.ExecuteSqlRawAsync(script, ct);
await db.Database.ExecuteSqlInterpolatedAsync($"""
    INSERT dbo.CatalogCodeDropReceipt(ReleaseId, Contract, TableHash)
    VALUES (1, {NameKeyReleaseSchema.DropContract}, {Convert.FromHexString(NameKeyReleaseSchema.TableHash)});
    """, ct);
await NameKeyReleaseSchema.VerifyDroppedAsync(db, ct);
await tx.CommitAsync(ct);
await Console.Out.WriteLineAsync("CATALOG_CODE_DROP=APPLIED");
return 0;
