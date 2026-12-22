#if !NAME_KEY_DROP
using System.Text.RegularExpressions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NameKeyBridgeDropRefusalTests
{
    private static readonly bool[] ExpectedPreMigrateCheck = [false];
    private static readonly (string Table, string CodeColumn)[] LegacyCatalogColumns =
    [
        ("dbo.MemberOrchards", "OrchardCode"),
        ("dbo.Zones", "ZoneCode"),
        ("dbo.PlantingRows", "RowCode"),
        ("dbo.FruitTypes", "Code"),
        ("dbo.Varieties", "Code"),
    ];
    private static readonly string[] PhiStorageTables =
    [
        "dbo.PhiEvidenceDocuments",
        "dbo.PhiEvidenceRevisions",
        "dbo.VerifiedCareOccurrences",
    ];

    [Test]
    public void InitialiseAsync_WhenCatalogCodeDropReceiptExists_ThrowsInvalidOperationExceptionWithoutWrapping()
    {
        var catalog = BridgeSchemaCatalog.CreateFullExpand();
        catalog.HasDropReceipt = true;

        var initialiser = CreateInitialiser(catalog, out var connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await initialiser.InitialiseAsync(TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Is.Not.EqualTo("An error occurred while applying database migrations."));
            Assert.That(ex.Message, Does.Contain("Drop").IgnoreCase);
            Assert.That(catalog.MigrateCalls, Is.EqualTo(0), "MigrateAsync must not run when CatalogCodeDropReceipt exists.");
            Assert.That(catalog.SeedQueriedUsers, Is.False, "SeedAsync must not run when Drop refusal triggers.");
            Assert.That(connection.Commands.Count, Is.GreaterThanOrEqualTo(1));
        });
    }

    [TestCase("dbo.MemberOrchards", "OrchardCode")]
    [TestCase("dbo.Zones", "ZoneCode")]
    [TestCase("dbo.PlantingRows", "RowCode")]
    [TestCase("dbo.FruitTypes", "Code")]
    [TestCase("dbo.Varieties", "Code")]
    public void InitialiseAsync_WhenCatalogTableExistsWithoutLegacyCodeColumn_ThrowsInvalidOperationExceptionWithoutWrapping(
        string tableName,
        string missingColumn)
    {
        var catalog = BridgeSchemaCatalog.CreateFullExpand();
        catalog.RemoveColumn(tableName, missingColumn);

        var initialiser = CreateInitialiser(catalog, out var connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await initialiser.InitialiseAsync(TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Is.Not.EqualTo("An error occurred while applying database migrations."));
            Assert.That(ex.Message, Does.Contain("legacy").Or.Contain("Drop").IgnoreCase);
            Assert.That(catalog.MigrateCalls, Is.EqualTo(0), "MigrateAsync must not run when an existing catalog table lacks its legacy code column.");
            Assert.That(catalog.SeedQueriedUsers, Is.False, "SeedAsync must not run when a legacy code column is missing.");
            Assert.That(connection.Commands.Count, Is.GreaterThanOrEqualTo(1));
        });
    }

    [TestCase("PostMigrateDropReceipt")]
    [TestCase("PostMigrateMissingZonesTable")]
    [TestCase("PostMigrateMissingRowCodeColumn")]
    public void InitialiseAsync_WhenPostMigrateSchemaIsInvalid_ThrowsInvalidOperationExceptionBeforeSeed(string scenario)
    {
        var catalog = BridgeSchemaCatalog.CreateEmpty(canConnect: true);
        catalog.OnAfterMigrate = () =>
        {
            switch (scenario)
            {
                case "PostMigrateDropReceipt":
                    catalog.PopulateFullExpand();
                    catalog.HasDropReceipt = true;
                    break;
                case "PostMigrateMissingZonesTable":
                    catalog.PopulateFullExpand();
                    catalog.RemoveTable("dbo.Zones");
                    break;
                case "PostMigrateMissingRowCodeColumn":
                    catalog.PopulateFullExpand();
                    catalog.RemoveColumn("dbo.PlantingRows", "RowCode");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
            }
        };

        var initialiser = CreateInitialiser(catalog, out _);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await initialiser.InitialiseAsync(TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Is.Not.EqualTo("An error occurred while applying database migrations."));
            Assert.That(catalog.MigrateCalls, Is.EqualTo(1));
            Assert.That(catalog.SeedQueriedUsers, Is.False, "SeedAsync must be blocked when post-migrate verification fails.");
        });
    }

    [TestCase("dbo.PhiEvidenceDocuments")]
    [TestCase("dbo.PhiEvidenceRevisions")]
    [TestCase("dbo.VerifiedCareOccurrences")]
    public void InitialiseAsync_WhenPostMigratePhiStorageTableIsMissing_ThrowsInvalidOperationExceptionBeforeSeed(string table)
    {
        var catalog = BridgeSchemaCatalog.CreateFullExpand();
        catalog.OnAfterMigrate = () => catalog.RemoveTable(table);

        var initialiser = CreateInitialiser(catalog, out _);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await initialiser.InitialiseAsync(TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(ex!.Message, Does.Contain("requires the PHI evidence storage tables"));
            Assert.That(catalog.MigrateCalls, Is.EqualTo(1));
            Assert.That(catalog.SeedQueriedUsers, Is.False);
        });
    }

    [TestCase("UncreatedDatabase")]
    [TestCase("EmptyZeroTables")]
    [TestCase("HistoricalPre20261020ZeroCatalogTables")]
    [TestCase("HistoricalPre20261022ThreeCatalogTables")]
    [TestCase("ExpandDatabase")]
    [TestCase("EnforceDatabase")]
    public async Task InitialiseAsync_WhenDatabaseIsCompatibleBridgeOrHistoricalState_MigratesAndSeeds(string scenario)
    {
        var catalog = scenario switch
        {
            "UncreatedDatabase" => BridgeSchemaCatalog.CreateEmpty(canConnect: false),
            "EmptyZeroTables" => BridgeSchemaCatalog.CreateEmpty(canConnect: true),
            "HistoricalPre20261020ZeroCatalogTables" => BridgeSchemaCatalog.CreateEmpty(canConnect: true),
            "HistoricalPre20261022ThreeCatalogTables" => BridgeSchemaCatalog.CreatePre20261022ThreeTables(),
            "ExpandDatabase" => BridgeSchemaCatalog.CreateFullExpand(),
            "EnforceDatabase" => BridgeSchemaCatalog.CreateEnforce(),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null),
        };

        var initialiser = CreateInitialiser(catalog, out var connection);

        await initialiser.InitialiseAsync(TestContext.CurrentContext.CancellationToken);

        Assert.Multiple(() =>
        {
            Assert.That(catalog.MigrateCalls, Is.EqualTo(1));
            Assert.That(catalog.SeedQueriedUsers, Is.True, "Compatible databases must reach SeedAsync.");
            Assert.That(catalog.GuardChecksObserved, Contains.Item(true), "Post-migrate verification must enforce all 5 tables and columns.");
            if (scenario == "UncreatedDatabase")
            {
                Assert.That(catalog.GuardChecksObserved, Does.Not.Contain(false),
                    "Pre-migrate guard must skip SQL inspection when CanConnectAsync is false.");
            }
            else
            {
                Assert.That(catalog.GuardChecksObserved, Contains.Item(false),
                    "Pre-migrate guard must inspect an existing reachable database before MigrateAsync.");
            }

            Assert.That(connection.Commands.Count, Is.GreaterThanOrEqualTo(2));
        });
    }

    [Test]
    public void InitialiseAsync_WhenCanConnectFalseAndMigrateThrows_PreservesMigrationExceptionWrapper()
    {
        var catalog = BridgeSchemaCatalog.CreateEmpty(canConnect: false);
        catalog.MigrateException = new InvalidOperationException("Simulated SQL connectivity failure.");

        var initialiser = CreateInitialiser(catalog, out _);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await initialiser.InitialiseAsync(TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Is.EqualTo("An error occurred while applying database migrations."));
            Assert.That(ex.InnerException, Is.SameAs(catalog.MigrateException));
            Assert.That(catalog.MigrateCalls, Is.EqualTo(1));
            Assert.That(catalog.SeedQueriedUsers, Is.False);
        });
    }

    [Test]
    public async Task VerifyAsync_WhenCatalogCodeDropReceiptExists_ThrowsInvalidOperationExceptionBeforeMigrate()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = BridgeSchemaCatalog.CreateFullExpand();
        catalog.HasDropReceipt = true;

        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => EvaluateReader(cmd, catalog));
        await using var provider = BuildServiceProvider(connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyBridgeStartup.VerifyAsync(provider, ct));

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Does.Contain("Drop").IgnoreCase);
            Assert.That(catalog.GuardChecksObserved, Is.EqualTo(ExpectedPreMigrateCheck));
        });
    }

    [TestCase("dbo.MemberOrchards", "OrchardCode")]
    [TestCase("dbo.Zones", "ZoneCode")]
    [TestCase("dbo.PlantingRows", "RowCode")]
    [TestCase("dbo.FruitTypes", "Code")]
    [TestCase("dbo.Varieties", "Code")]
    public async Task VerifyAsync_WhenCatalogTableExistsWithoutLegacyCodeColumn_ThrowsInvalidOperationException(
        string tableName,
        string missingColumn)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = BridgeSchemaCatalog.CreateFullExpand();
        catalog.RemoveColumn(tableName, missingColumn);

        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => EvaluateReader(cmd, catalog));
        await using var provider = BuildServiceProvider(connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyBridgeStartup.VerifyAsync(provider, ct));

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Does.Contain("legacy").Or.Contain("Drop").IgnoreCase);
            Assert.That(catalog.GuardChecksObserved, Is.EqualTo(ExpectedPreMigrateCheck));
        });
    }

    [TestCase("EmptyZeroTables")]
    [TestCase("HistoricalPre20261022ThreeCatalogTables")]
    [TestCase("ExpandDatabase")]
    [TestCase("EnforceDatabase")]
    public async Task VerifyAsync_WhenDatabaseIsCompatibleBridgeOrHistoricalState_Succeeds(string scenario)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = scenario switch
        {
            "EmptyZeroTables" => BridgeSchemaCatalog.CreateEmpty(canConnect: true),
            "HistoricalPre20261022ThreeCatalogTables" => BridgeSchemaCatalog.CreatePre20261022ThreeTables(),
            "ExpandDatabase" => BridgeSchemaCatalog.CreateFullExpand(),
            "EnforceDatabase" => BridgeSchemaCatalog.CreateEnforce(),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null),
        };

        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => EvaluateReader(cmd, catalog));
        await using var provider = BuildServiceProvider(connection);

        await NameKeyBridgeStartup.VerifyAsync(provider, ct);

        Assert.That(catalog.GuardChecksObserved, Is.EqualTo(ExpectedPreMigrateCheck));
    }

    private static ServiceProvider BuildServiceProvider(OfflineSqlConnection connection)
    {
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connection, sql => sql.UseNetTopologySuite()));
        return services.BuildServiceProvider();
    }

    private static ApplicationDbContextInitialiser CreateInitialiser(
        BridgeSchemaCatalog catalog,
        out OfflineSqlConnection connection)
    {
        connection = new OfflineSqlConnection(
            readerHandler: cmd => EvaluateReader(cmd, catalog),
            contextState: catalog);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection, sql => sql.UseNetTopologySuite())
            .ReplaceService<IDatabaseCreator, BridgeTestDatabaseCreator>()
            .ReplaceService<IMigrator, BridgeTestMigrator>()
            .Options;

        var db = new ApplicationDbContext(options);
        return new ApplicationDbContextInitialiser(
            db,
            new DummyPasswordHasher(),
            new OptionsWrapper<SeedAdminOptions>(new SeedAdminOptions
            {
                Email = "admin@example.com",
                Password = "ValidAdminPassword@123!",
            }),
            NullLogger<ApplicationDbContextInitialiser>.Instance);
    }

    private static OfflineSqlDataReader EvaluateReader(ExecutedSqlCommand cmd, BridgeSchemaCatalog catalog)
    {
        if (cmd.CommandText.Contains("FROM [Users]", StringComparison.Ordinal))
        {
            catalog.SeedQueriedUsers = true;
            return new OfflineSqlDataReader(["Value"], [typeof(bool)], [[true]]);
        }

        if (cmd.CommandText.Contains("dbo.CatalogCodeDropReceipt", StringComparison.Ordinal)
            && cmd.CommandText.Contains("dbo.MemberOrchards", StringComparison.Ordinal))
        {
            var requireAllTables = AssertBridgeGuardSql(cmd);
            catalog.GuardChecksObserved.Add(requireAllTables);
            return OfflineSqlDataReader.SingleInt("Value", catalog.IsCompatible(requireAllTables) ? 1 : 0);
        }

        if (cmd.CommandText.Contains("dbo.PhiEvidenceDocuments", StringComparison.Ordinal))
        {
            Assert.That(cmd.Parameters, Is.Empty);
            foreach (var table in PhiStorageTables)
            {
                Assert.That(cmd.CommandText, Does.Contain($"OBJECT_ID(N'{table}', N'U') IS NOT NULL"));
            }

            return OfflineSqlDataReader.SingleInt("Value", catalog.HasPhiStorage() ? 1 : 0);
        }

        throw new InvalidOperationException($"Unexpected SQL query in Bridge guard test: {cmd.CommandText}");
    }

    private static bool AssertBridgeGuardSql(ExecutedSqlCommand cmd)
    {
        Assert.That(cmd.Parameters, Has.Count.EqualTo(1), "Bridge guard query must pass the requireAllTables bit parameter.");
        Assert.That(cmd.Parameters[0].Value, Is.TypeOf<bool>(), "Bridge guard parameter must be boolean.");
        var requireAllTables = (bool)cmd.Parameters[0].Value!;

        var parameterTokens = cmd.Parameters
            .Select((p, i) => (Name: "@" + p.Name.TrimStart('@'), Token: $"@arg{i}"))
            .ToDictionary(p => p.Name, p => p.Token, StringComparer.Ordinal);
        var actual = NormalizeSql(Regex.Replace(cmd.CommandText, "@\\w+", match => parameterTokens.GetValueOrDefault(match.Value, match.Value)));
        var projection = Regex.Match(actual, @"^SELECT TOP\(2\) (\[[A-Za-z0-9_]+\])\.\[Value\] FROM \( (.*) \) AS (\[[A-Za-z0-9_]+\])$");
        Assert.That(projection.Success, Is.True, "Expected EF's scalar SingleAsync projection.");
        Assert.That(projection.Groups[1].Value, Is.EqualTo(projection.Groups[3].Value));

        var body = projection.Groups[2].Value;
        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Contain("OBJECT_ID(N'dbo.CatalogCodeDropReceipt', N'U') IS NULL"));
            foreach (var (table, column) in LegacyCatalogColumns)
            {
                Assert.That(body, Does.Contain($"(N'{table}', N'{column}')"));
            }

            Assert.That(body, Does.Contain("(@arg0 = 1 OR OBJECT_ID("));
            Assert.That(body, Does.Contain("sys.columns"));
        });

        return requireAllTables;
    }

    private static string NormalizeSql(string sql) =>
        string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private sealed class BridgeSchemaCatalog
    {
        private readonly Dictionary<string, HashSet<string>> _tables = new(StringComparer.Ordinal);

        public bool CanConnect { get; set; }
        public bool HasDropReceipt { get; set; }
        public bool HasEnforceReceipt { get; set; }
        public int MigrateCalls { get; set; }
        public bool SeedQueriedUsers { get; set; }
        public Exception? MigrateException { get; set; }
        public Action? OnAfterMigrate { get; set; }
        public List<bool> GuardChecksObserved { get; } = [];

        public static BridgeSchemaCatalog CreateEmpty(bool canConnect) => new()
        {
            CanConnect = canConnect,
        };

        public static BridgeSchemaCatalog CreatePre20261022ThreeTables()
        {
            var catalog = new BridgeSchemaCatalog { CanConnect = true };
            catalog.AddTableWithColumn("dbo.MemberOrchards", "OrchardCode");
            catalog.AddTableWithColumn("dbo.FruitTypes", "Code");
            catalog.AddTableWithColumn("dbo.Varieties", "Code");
            return catalog;
        }

        public static BridgeSchemaCatalog CreateFullExpand()
        {
            var catalog = new BridgeSchemaCatalog { CanConnect = true };
            catalog.PopulateFullExpand();
            return catalog;
        }

        public static BridgeSchemaCatalog CreateEnforce()
        {
            var catalog = CreateFullExpand();
            catalog.HasEnforceReceipt = true;
            return catalog;
        }

        public void PopulateFullExpand()
        {
            CanConnect = true;
            foreach (var (table, column) in LegacyCatalogColumns)
            {
                AddTableWithColumn(table, column);
            }
        }

        public void AddTableWithColumn(string table, string column)
        {
            if (!_tables.TryGetValue(table, out var columns))
            {
                columns = new HashSet<string>(StringComparer.Ordinal);
                _tables[table] = columns;
            }

            columns.Add(column);
        }

        public void RemoveTable(string table) => _tables.Remove(table);

        public void PopulatePhiStorage()
        {
            foreach (var table in PhiStorageTables)
            {
                _tables.TryAdd(table, new HashSet<string>(StringComparer.Ordinal));
            }
        }

        public bool HasPhiStorage() => PhiStorageTables.All(_tables.ContainsKey);

        public void RemoveColumn(string table, string column)
        {
            if (_tables.TryGetValue(table, out var columns))
            {
                columns.Remove(column);
            }
        }

        public bool IsCompatible(bool requireAllTables)
        {
            if (HasDropReceipt)
            {
                return false;
            }

            foreach (var (table, column) in LegacyCatalogColumns)
            {
                if (!_tables.TryGetValue(table, out var columns))
                {
                    if (requireAllTables)
                    {
                        return false;
                    }

                    continue;
                }

                if (!columns.Contains(column))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private sealed class BridgeTestDatabaseCreator(IRelationalConnection connection) : IDatabaseCreator
    {
        private BridgeSchemaCatalog Catalog =>
            (BridgeSchemaCatalog)((OfflineSqlConnection)connection.DbConnection).ContextState!;

        public bool CanConnect() => Catalog.CanConnect;

        public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Catalog.CanConnect);
        }

        public bool EnsureCreated() => throw new NotSupportedException();
        public Task<bool> EnsureCreatedAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public bool EnsureDeleted() => throw new NotSupportedException();
        public Task<bool> EnsureDeletedAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class BridgeTestMigrator(IRelationalConnection connection) : IMigrator
    {
        private BridgeSchemaCatalog Catalog =>
            (BridgeSchemaCatalog)((OfflineSqlConnection)connection.DbConnection).ContextState!;

        public void Migrate(string? targetMigration = null) => throw new NotSupportedException();

        public Task MigrateAsync(string? targetMigration = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Catalog.MigrateCalls++;
            if (Catalog.MigrateException is not null)
            {
                throw Catalog.MigrateException;
            }

            Catalog.PopulatePhiStorage();
            if (Catalog.OnAfterMigrate is not null)
            {
                Catalog.OnAfterMigrate();
            }
            else
            {
                Catalog.PopulateFullExpand();
            }

            return Task.CompletedTask;
        }

        public string GenerateScript(
            string? fromMigration = null,
            string? toMigration = null,
            MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default) =>
            throw new NotSupportedException();

        public bool HasPendingModelChanges() => false;
    }

    private sealed class DummyPasswordHasher : IPasswordHasher
    {
        public string HashPassword(string password) => $"hash_{password}";
        public PasswordCheckResult VerifyHashedPassword(string hashedPassword, string providedPassword) => PasswordCheckResult.Success;
    }
}
#endif
