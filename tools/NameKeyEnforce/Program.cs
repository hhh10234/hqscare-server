using System.Data;
using System.Text.RegularExpressions;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

if (args is not ["--disposable-sql-host", var expectedHost] ||
    !Regex.IsMatch(expectedHost, "^[a-f0-9]{12}$") || !OperatingSystem.IsLinux() || !File.Exists("/.dockerenv"))
{
    throw new InvalidOperationException("This package may only run in the verified disposable container harness.");
}

var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
if (connection.DataSource != "localhost" || connection.InitialCatalog != "HQSCareDb_IntegrationTests" ||
    connection.FailoverPartner.Length != 0 || connection.AttachDBFilename.Length != 0)
{
    throw new InvalidOperationException("The SQL endpoint does not match the disposable integration database guard.");
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
var ct = cancellation.Token;
var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection.ConnectionString, o => o.UseNetTopologySuite());
await using var db = new ApplicationDbContext(options.Options);
await db.Database.OpenConnectionAsync(ct);
var server = await db.Database.SqlQueryRaw<string>("SELECT CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) AS [Value]").SingleAsync(ct);
if (!string.Equals(server, expectedHost, StringComparison.Ordinal))
{
    throw new InvalidOperationException("The SQL server identity does not match the disposable container.");
}

await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
await db.Database.ExecuteSqlRawAsync("""
    SET LOCK_TIMEOUT 5000;
    DECLARE @rows bigint;
    SELECT @rows = COUNT_BIG(*) FROM dbo.MemberOrchards WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.Zones WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.PlantingRows WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.FruitTypes WITH (TABLOCKX, HOLDLOCK);
    SELECT @rows = COUNT_BIG(*) FROM dbo.Varieties WITH (TABLOCKX, HOLDLOCK);
    """, ct);
if (await NameKeyReleaseSchema.IsEnforcedAsync(db, ct))
{
    await tx.CommitAsync(ct);
    await Console.Out.WriteLineAsync("NAME_KEY_ENFORCE=NO_OP");
    return 0;
}

var scans = await new NameKeyBackfill(db).ReconcileAsync(500, ct);
foreach (var scan in scans)
{
    await Console.Out.WriteLineAsync($"{scan.Table}: scanned={scan.Scanned} missing={scan.Missing} stale={scan.Stale} invalid={scan.Invalid} empty={scan.Empty} collisionGroups={scan.CollisionGroups}");
}
if (scans.Any(s => s.Missing != 0 || s.Stale != 0 || s.Invalid != 0 || s.Empty != 0 || s.CollisionGroups != 0))
{
    await tx.RollbackAsync(ct);
    await Console.Out.WriteLineAsync("NAME_KEY_ENFORCE=BLOCKED");
    return 2;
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
    CREATE TABLE dbo.NameKeyReleaseReceipt (ReleaseId int NOT NULL PRIMARY KEY CHECK (ReleaseId = 1),
        Contract varchar(32) NOT NULL, TableHash binary(32) NOT NULL);
    """, ct);
await db.Database.ExecuteSqlInterpolatedAsync($"""
    INSERT dbo.NameKeyReleaseReceipt(ReleaseId, Contract, TableHash)
    VALUES (1, {NameKeyReleaseSchema.Contract}, {Convert.FromHexString(NameKeyReleaseSchema.TableHash)});
    """, ct);
if (!await NameKeyReleaseSchema.IsEnforcedAsync(db, ct))
{
    throw new InvalidOperationException("Enforce DDL did not produce the required schema and V1 receipt.");
}
await tx.CommitAsync(ct);
await Console.Out.WriteLineAsync("NAME_KEY_ENFORCE=APPLIED");
return 0;
