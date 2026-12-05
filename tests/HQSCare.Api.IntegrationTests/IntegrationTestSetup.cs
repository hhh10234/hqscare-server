using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
#endif

namespace HQSCare.Api.IntegrationTests;

[SetUpFixture]
public class IntegrationTestSetup
{
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    private static DropIntegrationSlot? _dropSlot;

    private static DropIntegrationSlot ActiveDropSlot =>
        _dropSlot ?? throw new InvalidOperationException("The Drop integration slot has not been acquired.");

    internal static Task VerifyDropDdlTargetAsync(SqlConnection connection, CancellationToken ct) =>
        ActiveDropSlot.VerifyRuntimeConnectionAsync(connection, ct);

    internal static Task VerifyDropOwnershipAsync(CancellationToken ct) => ActiveDropSlot.VerifyOwnershipAsync(ct);
#endif

    [OneTimeSetUp]
    public async Task OneTimeSetUpAsync()
    {
        var connectionString = CustomWebApplicationFactory.GetIntegrationConnectionString();

        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString);

#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        connectionString = new SqlConnectionStringBuilder(connectionString) { Pooling = false, ConnectRetryCount = 0 }.ConnectionString;
#endif
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString, sqlOptions => sqlOptions.UseNetTopologySuite())
            .Options;

        await using var context = new ApplicationDbContext(options);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        // The release harness provisions a new database and applies the actual Enforce and Drop packages.
        // Refuse an unprepared database rather than recreate it or fake release receipts here.
        var ct = TestContext.CurrentContext.CancellationToken;
        _dropSlot = await DropIntegrationSlot.AcquireAsync(connectionString, ct);
        await context.Database.OpenConnectionAsync(ct);
        await _dropSlot.VerifyRuntimeAsync(context, ct);
        await context.Database.ExecuteSqlRawAsync(
            "ALTER DATABASE CURRENT SET ALLOW_SNAPSHOT_ISOLATION ON;", ct);
        await _dropSlot.VerifyRuntimeAsync(context, ct);
        var initialiser = new ApplicationDbContextInitialiser(context, new PasswordHasher(), Options.Create(new SeedAdminOptions
        {
            Username = CustomWebApplicationFactory.DefaultTestAdminUsername,
            Email = CustomWebApplicationFactory.DefaultTestAdminEmail,
            Password = CustomWebApplicationFactory.DefaultTestAdminPassword,
        }), NullLogger<ApplicationDbContextInitialiser>.Instance);
        await initialiser.SeedAsync(ct);
#else
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        SqlConnection.ClearAllPools();
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DECLARE @sql nvarchar(max) = N'ALTER DATABASE ' + QUOTENAME(DB_NAME()) + N' SET ALLOW_SNAPSHOT_ISOLATION ON;';
            EXEC (@sql);
            """;
        await cmd.ExecuteNonQueryAsync();
        SqlConnection.ClearAllPools();
#endif
    }

#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    [OneTimeTearDown]
    public async Task ReleaseDropSlotAsync()
    {
        if (_dropSlot is not null)
        {
            await _dropSlot.DisposeAsync();
            _dropSlot = null;
        }
    }
#endif
}
