using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NUnit.Framework;
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
using System.Diagnostics;
#if NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.EntityFrameworkCore.Metadata;
#endif
#else
using Microsoft.EntityFrameworkCore.Storage;
#endif

namespace HQSCare.Api.IntegrationTests.Common;

internal static class HistoricalMigrationDatabase
{
    internal static DbContextOptions<ApplicationDbContext> CreateOfflineModelOptions()
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
#if NAME_KEY_DROP
        builder.ReplaceService<IModelCustomizer, ExpandModelCustomizer>();
#endif
        return builder.UseSqlServer(sql => sql.UseNetTopologySuite()).Options;
    }

#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    private const string DatabaseName = "HQSCareHistory_IntegrationTests";
    private const string ContinuityDatabaseName = "HQSCareDb_IntegrationTests";
    private const string SlotLock = "HQSCareHistoricalMigrationTests";

    private static bool IsContinuityDatabase(ApplicationDbContext db) =>
        new SqlConnectionStringBuilder(db.Database.GetConnectionString()).InitialCatalog == ContinuityDatabaseName;
#else
    private static readonly string DatabasePrefix = $"HQSCareHistory_{Guid.NewGuid():N}_";
    private const string DatabaseSuffix = "_IntegrationTests";
#endif

    internal static DbContextOptions<ApplicationDbContext> CreateOptions(bool authContinuity = false)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
        var integrationConnection = CustomWebApplicationFactory.GetIntegrationConnectionString();
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        var connection = new SqlConnectionStringBuilder(integrationConnection);
        if (connection.DataSource != "localhost" || connection.AttachDBFilename.Length != 0 ||
            !OperatingSystem.IsLinux() || !File.Exists("/.dockerenv"))
        {
            throw new InvalidOperationException("Historical migrations require the isolated Drop test harness.");
        }

        connection.InitialCatalog = authContinuity ? ContinuityDatabaseName : DatabaseName;
        // Keep the historical test connections and the reset lease out of the pool.
        connection.Pooling = false;
        connection.ConnectRetryCount = 0;
        var testName = TestContext.CurrentContext.Test.Name;
        connection.ApplicationName = "HQSCare history " + testName[..Math.Min(testName.Length, 110)];
#if NAME_KEY_DROP
        builder.ReplaceService<IModelCustomizer, ExpandModelCustomizer>();
#endif
        return builder.UseSqlServer(connection.ConnectionString, sql => sql.UseNetTopologySuite()).Options;
#else
        var connection = new SqlConnectionStringBuilder(integrationConnection)
        {
            InitialCatalog = $"{DatabasePrefix}{Guid.NewGuid():N}{DatabaseSuffix}",
            Pooling = false,
            ConnectRetryCount = 0,
        };
        return builder.UseSqlServer(connection.ConnectionString, sql => sql.UseNetTopologySuite()).Options;
#endif
    }

    internal static async Task<ResetLease> ResetAndMigrateAsync(ApplicationDbContext db, string? targetMigration = null)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var lease = await AcquireResetTargetAsync(db, ct);
        try
        {
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
            await lease.ResetAndMigrateAsync(targetMigration);
#else
            await lease.MigrateNewDatabaseAsync(targetMigration, ct);
#endif
            return lease;
        }
        catch
        {
            try
            {
                await lease.DisposeAsync();
            }
            catch (Exception cleanupError)
            {
                await TestContext.Error.WriteLineAsync($"Historical migration cleanup also failed ({cleanupError.GetType().Name}).");
            }
            throw;
        }
    }

    private static async Task<ResetLease> AcquireResetTargetAsync(ApplicationDbContext db, CancellationToken ct)
    {
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        var connection = new SqlConnectionStringBuilder(db.Database.GetConnectionString());
        var host = Environment.GetEnvironmentVariable("HQSCARE_TEST_SQL_HOST");
        if (connection.DataSource != "localhost" || connection.InitialCatalog is not (DatabaseName or ContinuityDatabaseName) ||
            connection.Pooling || connection.ConnectRetryCount != 0 ||
            connection.FailoverPartner.Length != 0 || connection.AttachDBFilename.Length != 0 ||
            host is not { Length: 12 } || !host.All(char.IsAsciiHexDigitLower) ||
            !OperatingSystem.IsLinux() || !File.Exists("/.dockerenv"))
        {
            throw new InvalidOperationException("The historical SQL connection does not match the isolated test slot.");
        }

        await VerifyTargetAsync(db, ct);
        var session = new SqlConnection(connection.ConnectionString);
        var lease = new ResetLease(db, session);
        try
        {
            await session.OpenAsync(ct);
            await using var command = session.CreateCommand();
            command.CommandText = """
                IF DB_NAME() <> @database OR CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) <> @host
                    THROW 51101, 'The historical migration lease session target did not match.', 1;
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = @resource, @LockMode = N'Exclusive',
                    @LockOwner = N'Session', @LockTimeout = 0;
                IF @result < 0
                BEGIN
                    DECLARE @holders nvarchar(1500);
                    SELECT @holders = STRING_AGG(CONCAT(l.request_session_id, ':', s.program_name), ', ')
                    FROM sys.dm_tran_locks l
                    JOIN sys.dm_exec_sessions s ON s.session_id = l.request_session_id
                    WHERE l.resource_database_id = DB_ID() AND l.resource_type = N'APPLICATION'
                      AND l.resource_description LIKE N'%' + @resource + N'%'
                      AND l.request_status = N'GRANT';
                    DECLARE @message nvarchar(2048) = CONCAT(
                        N'The historical migration slot could not be acquired. Result=', @result, N'; holders=', COALESCE(@holders, N'none'));
                    THROW 51101, @message, 1;
                END;
                """;
            command.Parameters.AddWithValue("@database", connection.InitialCatalog);
            command.Parameters.AddWithValue("@host", host);
            command.Parameters.AddWithValue("@resource", SlotLock);
            await command.ExecuteNonQueryAsync(ct);
            await lease.VerifyAsync(ct);
            return lease;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
#else
        VerifyDisposableTarget(db);
        if (await db.GetService<IRelationalDatabaseCreator>().ExistsAsync(ct))
        {
            throw new InvalidOperationException("The disposable historical database already exists.");
        }
        return new ResetLease(db, db.Database.GetDbConnection().Database);
#endif
    }

#if !NAME_KEY_DROP && !NAME_KEY_ENFORCE
    private static string VerifyDisposableTarget(ApplicationDbContext db)
    {
        var connection = new SqlConnectionStringBuilder(db.Database.GetConnectionString());
        var database = connection.InitialCatalog;
        if (database.Length != DatabasePrefix.Length + 32 + DatabaseSuffix.Length ||
            !database.StartsWith(DatabasePrefix, StringComparison.Ordinal) ||
            !database.EndsWith(DatabaseSuffix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(database.AsSpan(DatabasePrefix.Length, 32), "N", out _) ||
            connection.Pooling || connection.ConnectRetryCount != 0)
        {
            throw new InvalidOperationException("The historical connection is not an isolated database for this test run.");
        }
        connection.InitialCatalog = CustomWebApplicationFactory.IntegrationDatabaseName;
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connection.ConnectionString);
        return database;
    }
#endif

    private static async Task VerifyTargetAsync(ApplicationDbContext db, CancellationToken ct)
    {
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        await IntegrationTestSetup.VerifyDropOwnershipAsync(ct);
        var continuity = IsContinuityDatabase(db);
        var host = Environment.GetEnvironmentVariable("HQSCARE_TEST_SQL_HOST");
        var slot = ReadSlot(continuity ? "HQSCARE_TEST_CONTINUITY_SLOT" : "HQSCARE_TEST_HISTORICAL_SLOT");
        var database = continuity ? ContinuityDatabaseName : DatabaseName;
        var property = continuity ? "CatalogCodeDropHarnessSlot" : "HQSCareHistoricalHarnessSlot";
        var matches = await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) = {host}
                AND DB_NAME() = {database}
                AND TRY_CONVERT(uniqueidentifier, (SELECT value FROM sys.extended_properties
                    WHERE class = 0 AND name = {property})) = {slot}
                AND ({continuity} = 1 OR (OBJECT_ID(N'dbo.NameKeyReleaseReceipt', N'U') IS NULL
                    AND OBJECT_ID(N'dbo.CatalogCodeDropReceipt', N'U') IS NULL))
            THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync(ct);
        if (matches != 1)
        {
            throw new InvalidOperationException("Historical SQL server, database, schema or slot did not match.");
        }
#else
        var database = VerifyDisposableTarget(db);
        var matches = await db.Database.SqlQuery<int>(
            $"SELECT CASE WHEN DB_NAME() = {database} THEN 1 ELSE 0 END AS [Value]").SingleAsync(ct);
        if (matches != 1)
        {
            throw new InvalidOperationException("The historical SQL database did not match the disposable target.");
        }
#endif
    }

    // A separate session keeps the lease independent of connection opens and closes by the EF migrator.
    internal sealed class ResetLease(
        ApplicationDbContext db
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        , SqlConnection session
#else
        , string database
#endif
        ) : IAsyncDisposable
    {
        internal async Task VerifyAsync(CancellationToken ct)
        {
#if !NAME_KEY_DROP && !NAME_KEY_ENFORCE
            VerifyLeaseTarget();
#endif
            await VerifyTargetAsync(db, ct);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
            await using var command = session.CreateCommand();
            command.CommandText = """
                SELECT CASE WHEN DB_NAME() = @database
                    AND CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) = @host
                    AND APPLOCK_MODE(N'public', @resource, N'Session') = N'Exclusive'
                THEN 1 ELSE 0 END;
                """;
            command.Parameters.AddWithValue("@database", IsContinuityDatabase(db) ? ContinuityDatabaseName : DatabaseName);
            command.Parameters.AddWithValue("@host", Environment.GetEnvironmentVariable("HQSCARE_TEST_SQL_HOST"));
            command.Parameters.AddWithValue("@resource", SlotLock);
            if (await command.ExecuteScalarAsync(ct) is not 1)
            {
                throw new InvalidOperationException("The historical migration slot lease was lost.");
            }
#endif
        }

        internal async Task ResetAndMigrateAsync(string? targetMigration = null)
        {
            var ct = TestContext.CurrentContext.CancellationToken;
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
            await VerifyAsync(ct);
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @sql NVARCHAR(MAX) = N'';
                SELECT @sql += N'ALTER TABLE ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) +
                               N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';' + CHAR(13)
                FROM sys.foreign_keys fk
                JOIN sys.tables t ON fk.parent_object_id = t.object_id
                JOIN sys.schemas s ON t.schema_id = s.schema_id;

                SELECT @sql += N'DROP TABLE ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N';' + CHAR(13)
                FROM sys.tables t
                JOIN sys.schemas s ON t.schema_id = s.schema_id;

                EXEC sp_executesql @sql;
                """, ct);
            await MigrateAsync(ct, targetMigration);
#else
            await DropIfCreatedAsync(ct);
            await MigrateNewDatabaseAsync(targetMigration, ct);
#endif
        }

        internal async Task MigrateAsync(CancellationToken ct, string? targetMigration = null)
        {
            await VerifyAsync(ct);
            await db.GetService<IMigrator>().MigrateAsync(targetMigration, ct);
            await VerifyAsync(ct);
        }

#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = session.CreateCommand();
                command.CommandText = """
                    DECLARE @result int;
                    EXEC @result = sys.sp_releaseapplock @Resource = @resource, @LockOwner = N'Session';
                    IF @result < 0 THROW 51101, 'The historical migration slot could not be released.', 1;
                    """;
                command.Parameters.AddWithValue("@resource", SlotLock);
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
            finally
            {
                await session.DisposeAsync();
            }
        }

        internal async Task<WebApplicationFactory<Program>> BindAuthHostAsync(CustomWebApplicationFactory factory, CancellationToken ct)
        {
            await VerifyAsync(ct);
            return await HistoricalMigrationDatabase.BindAuthHostAsync(db, factory, VerifyAsync, ct);
        }
#else
        public async ValueTask DisposeAsync() => await DropIfCreatedAsync(CancellationToken.None);

        internal async Task MigrateNewDatabaseAsync(string? targetMigration, CancellationToken ct)
        {
            VerifyLeaseTarget();
            await db.GetService<IMigrator>().MigrateAsync(targetMigration, ct);
            await VerifyAsync(ct);
        }

        internal async Task<WebApplicationFactory<Program>> BindAuthHostAsync(CustomWebApplicationFactory factory, CancellationToken ct)
        {
            await VerifyAsync(ct);
            var connection = db.Database.GetConnectionString();
            return factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:DefaultConnection", connection));
        }

        private void VerifyLeaseTarget()
        {
            if (VerifyDisposableTarget(db) != database)
            {
                throw new InvalidOperationException("The historical database changed during the test.");
            }
        }

        private async Task DropIfCreatedAsync(CancellationToken ct)
        {
            VerifyLeaseTarget();
            if (await db.GetService<IRelationalDatabaseCreator>().ExistsAsync(ct))
            {
                await VerifyAsync(ct);
                await db.Database.CloseConnectionAsync();
                await db.Database.EnsureDeletedAsync(ct);
            }
        }
#endif
    }

    internal static Task InsertInputProductAsync(ApplicationDbContext db, InputProduct product, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.InputProducts (Id, ProductName, Category, PurchasePackage, Brand, Manufacturer, ActiveIngredient, Status)
            VALUES ({product.Id}, {product.ProductName}, {product.Category}, {product.PurchasePackage},
                {product.Brand}, {product.Manufacturer}, {product.ActiveIngredient}, {product.Status.ToString()});
            """, ct);

    // Pre-Expand tables require their original codes and do not have NormalizedNameKey.
    internal static Task InsertFruitAsync(ApplicationDbContext db, FruitType fruit, string code, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.FruitTypes (Id, Code, Name, Description, Status)
            VALUES ({fruit.Id}, {code}, {fruit.Name}, {fruit.Description}, {fruit.Status.ToString()});
            """, ct);

    internal static Task InsertVarietyAsync(ApplicationDbContext db, Variety variety, string code, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.Varieties (Id, FruitTypeId, Code, Name, Description, Status)
            VALUES ({variety.Id}, {variety.FruitTypeId}, {code}, {variety.Name}, {variety.Description}, {variety.Status.ToString()});
            """, ct);

    internal static Task InsertOrchardAsync(ApplicationDbContext db, MemberOrchard orchard, string code, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
            VALUES ({orchard.Id}, {code}, {orchard.OrchardName}, {orchard.Address}, {orchard.ApproximateArea}, {orchard.Status.ToString()});
            """, ct);

    internal static Task InsertZoneAsync(ApplicationDbContext db, Zone zone, string code, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
            VALUES ({zone.Id}, {zone.MemberOrchardId}, {code}, {zone.ZoneName},
                geometry::STGeomFromText({zone.ZonePolygon.AsText()}, {zone.ZonePolygon.SRID}));
            """, ct);

    internal static Task InsertRowAsync(ApplicationDbContext db, PlantingRow row, string code, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.PlantingRows (Id, ZoneId, RowCode, RowName, RowLineGeometry)
            VALUES ({row.Id}, {row.ZoneId}, {code}, {row.RowName},
                geometry::STGeomFromText({row.RowLineGeometry.AsText()}, {row.RowLineGeometry.SRID}));
            """, ct);

#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    private static Guid ReadSlot(string variable) =>
        Guid.TryParseExact(Environment.GetEnvironmentVariable(variable), "D", out var slot) && slot != Guid.Empty
            ? slot : throw new InvalidOperationException("A historical SQL slot marker is required.");

    private static async Task<WebApplicationFactory<Program>> BindAuthHostAsync(
        ApplicationDbContext db, CustomWebApplicationFactory factory, Func<CancellationToken, Task> verify, CancellationToken ct)
    {
        if (!IsContinuityDatabase(db))
        {
            throw new InvalidOperationException("The auth continuity host requires the dedicated database.");
        }

        var host = Environment.GetEnvironmentVariable("HQSCARE_TEST_SQL_HOST")!;
        var slot = ReadSlot("HQSCARE_TEST_CONTINUITY_SLOT");
        var connection = db.Database.GetConnectionString()!;
        await RunPackageAsync("/enforce/task/HQSCare.NameKeyEnforce.dll", "NAME_KEY_ENFORCE=APPLIED", includeSlot: false);
        await verify(ct);
#if NAME_KEY_DROP
        await RunPackageAsync("/drop/drop-tool/HQSCare.NameKeyDrop.dll", "CATALOG_CODE_DROP=APPLIED", includeSlot: true);
        await verify(ct);
        await NameKeyReleaseSchema.VerifyDroppedAsync(db, ct);
#else
        await DropIntegrationSlot.VerifyEnforcedAsync(db, ct);
#endif
        return factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:DefaultConnection", connection));

        async Task RunPackageAsync(string assembly, string success, bool includeSlot)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(assembly)!,
            };
            start.ArgumentList.Add(assembly);
            start.ArgumentList.Add("--disposable-sql-host");
            start.ArgumentList.Add(host);
            if (includeSlot)
            {
                start.ArgumentList.Add("--slot");
                start.ArgumentList.Add(slot.ToString("D"));
            }
            start.Environment["ConnectionStrings__DefaultConnection"] = connection;
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the name key release package.");
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            // Do not put arbitrary subprocess output in NUnit logs; it may contain configuration data.
            var stderr = process.StandardError.ReadToEndAsync(ct);
            try
            {
                await process.WaitForExitAsync(ct);
                await Task.WhenAll(stdout, stderr);
                if (process.ExitCode != 0 || !(await stdout).Split('\n', StringSplitOptions.TrimEntries).Contains(success, StringComparer.Ordinal))
                {
                    throw new InvalidOperationException($"Auth continuity release step {success} failed (exit {process.ExitCode}).");
                }
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None);
                }
            }
        }
    }

    // Reverse only the five release mappings for historical checks. Using the snapshot as the
    // context model would make HasPendingModelChanges compare the snapshot against itself.
#if NAME_KEY_DROP
    private sealed class ExpandModelCustomizer(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            RestoreCatalogMapping<MemberOrchard>(modelBuilder, "OrchardCode");
            RestoreCatalogMapping<Zone>(modelBuilder, "ZoneCode", nameof(Zone.MemberOrchardId));
            RestoreCatalogMapping<PlantingRow>(modelBuilder, "RowCode", nameof(PlantingRow.ZoneId));
            RestoreCatalogMapping<FruitType>(modelBuilder, "Code");
            RestoreCatalogMapping<Variety>(modelBuilder, "Code", nameof(Variety.FruitTypeId), "UQ_Varieties_FruitType_Code");
            modelBuilder.Entity<FruitType>().HasIndex(x => x.Name).IsUnique();
        }

        private static void RestoreCatalogMapping<TEntity>(ModelBuilder modelBuilder, string code, string? scope = null, string? indexName = null)
            where TEntity : class
        {
            const string key = "NormalizedNameKey";
            var entity = modelBuilder.Entity<TEntity>();
            var dropIndex = entity.Metadata.FindIndex(scope is null ? [entity.Metadata.FindProperty(key)!] :
                [entity.Metadata.FindProperty(scope)!, entity.Metadata.FindProperty(key)!]);
            entity.Metadata.RemoveIndex(dropIndex!);
            entity.Property<byte[]>(key).IsRequired(false);
            entity.Property<string>(code).HasMaxLength(50).IsUnicode(false).IsRequired().Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            var legacyIndex = entity.HasIndex(scope is null ? [code] : [scope, code]).IsUnique();
            if (indexName is not null)
            {
                legacyIndex.HasDatabaseName(indexName);
            }
        }
    }
#endif
#endif
}
