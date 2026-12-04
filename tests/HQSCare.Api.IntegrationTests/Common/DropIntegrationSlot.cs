#if NAME_KEY_DROP || NAME_KEY_ENFORCE
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Common;

internal sealed class DropIntegrationSlot : IAsyncDisposable
{
    private const string RuntimeDatabase = CustomWebApplicationFactory.IntegrationDatabaseName;
    private const string RedisEndpoint = "localhost:6379";
    private const string RedisSlotKey = "hqscare:test:drop:slot";
    private const string LockName = "HQSCareDropIntegrationTests";
    private readonly SqlConnection _master;
    private readonly string _sqlHost;
    private readonly Guid _slot;

    private DropIntegrationSlot(SqlConnection master, string sqlHost, Guid slot)
    {
        _master = master;
        _sqlHost = sqlHost;
        _slot = slot;
    }

    internal static async Task<DropIntegrationSlot> AcquireAsync(string runtimeConnection, CancellationToken ct)
    {
        var connection = new SqlConnectionStringBuilder(runtimeConnection);
        var sqlHost = Environment.GetEnvironmentVariable("HQSCARE_TEST_SQL_HOST");
        if (!OperatingSystem.IsLinux() || !File.Exists("/.dockerenv") ||
            Environment.GetEnvironmentVariable("HQSCARE_TEST_REDIS_ENDPOINT") != RedisEndpoint ||
            Environment.GetEnvironmentVariable("HQSCARE_RUN_ISOLATED_NAME_KEY_ENFORCE") == "1" ||
            Environment.GetEnvironmentVariable("HQSCARE_RUN_ISOLATED_NAME_KEY_BACKFILL") == "1" ||
            connection.DataSource != "localhost" || connection.InitialCatalog != RuntimeDatabase ||
            connection.FailoverPartner.Length != 0 || connection.AttachDBFilename.Length != 0 ||
            sqlHost is not { Length: 12 } || !sqlHost.All(char.IsAsciiHexDigitLower) ||
            !Guid.TryParseExact(Environment.GetEnvironmentVariable("HQSCARE_TEST_RUNTIME_SLOT"), "D", out var slot) || slot == Guid.Empty)
        {
            throw new InvalidOperationException("Drop integration tests require the dedicated SQL and Redis harness.");
        }

        using var redis = await ConnectionMultiplexer.ConnectAsync(RedisEndpoint).WaitAsync(ct);
        if (await redis.GetDatabase().StringGetAsync(RedisSlotKey).WaitAsync(ct) != slot.ToString("D"))
        {
            throw new InvalidOperationException("Redis does not belong to the requested Drop integration slot.");
        }

        connection.InitialCatalog = "master";
        connection.Pooling = false;
        connection.ConnectRetryCount = 0;
        var master = new SqlConnection(connection.ConnectionString);
        try
        {
            await master.OpenAsync(ct);
            await using var command = master.CreateCommand();
            command.CommandText = """
                IF DB_NAME() <> N'master' OR CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) <> @host
                    THROW 51101, 'Drop integration SQL host did not match.', 1;
                DECLARE @lease int;
                EXEC @lease = sys.sp_getapplock @Resource = @resource, @LockMode = N'Exclusive',
                    @LockOwner = N'Session', @LockTimeout = 0;
                IF @lease < 0 THROW 51101, 'The Drop integration slot is already in use.', 1;
                """;
            command.Parameters.AddWithValue("@host", sqlHost);
            command.Parameters.AddWithValue("@resource", LockName);
            await command.ExecuteNonQueryAsync(ct);
            return new(master, sqlHost, slot);
        }
        catch
        {
            await master.DisposeAsync();
            throw;
        }
    }

    internal async Task VerifyRuntimeAsync(ApplicationDbContext db, CancellationToken ct)
    {
        await VerifyRuntimeConnectionAsync((SqlConnection)db.Database.GetDbConnection(), ct);
#if NAME_KEY_DROP
        await NameKeyReleaseSchema.VerifyDroppedAsync(db, ct);
#else
        await VerifyEnforcedAsync(db, ct);
#endif
    }

    internal static async Task VerifyEnforcedAsync(ApplicationDbContext db, CancellationToken ct)
    {
        if (!await NameKeyReleaseSchema.IsEnforcedAsync(db, ct) ||
            await NameKeyReleaseSchema.HasDropReceiptTableAsync(db, ct))
        {
            throw new InvalidOperationException(
                "The Enforce API requires an Enforce database without CatalogCodeDropReceipt.");
        }
    }

    internal async Task VerifyRuntimeConnectionAsync(SqlConnection runtime, CancellationToken ct)
    {
        var connection = new SqlConnectionStringBuilder(runtime.ConnectionString);
        if (connection.DataSource != "localhost" || connection.InitialCatalog != RuntimeDatabase ||
            connection.FailoverPartner.Length != 0 || connection.AttachDBFilename.Length != 0)
        {
            throw new InvalidOperationException("The runtime SQL connection does not match the Drop integration slot.");
        }

        await VerifyOwnershipAsync(ct);

        await using var targetCheck = runtime.CreateCommand();
        targetCheck.CommandText = """
            SELECT CASE WHEN CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) = @host
                AND DB_NAME() = @database
                AND TRY_CONVERT(uniqueidentifier, (SELECT value FROM sys.extended_properties
                    WHERE class = 0 AND name = N'CatalogCodeDropHarnessSlot')) = @slot
            THEN 1 ELSE 0 END;
            """;
        targetCheck.Parameters.AddWithValue("@host", _sqlHost);
        targetCheck.Parameters.AddWithValue("@database", RuntimeDatabase);
        targetCheck.Parameters.AddWithValue("@slot", _slot);
        if (await targetCheck.ExecuteScalarAsync(ct) is not 1)
        {
            throw new InvalidOperationException("The runtime SQL database does not belong to the Drop integration slot.");
        }
    }

    internal async Task VerifyOwnershipAsync(CancellationToken ct)
    {
        using var redis = await ConnectionMultiplexer.ConnectAsync(RedisEndpoint).WaitAsync(ct);
        if (await redis.GetDatabase().StringGetAsync(RedisSlotKey).WaitAsync(ct) != _slot.ToString("D"))
        {
            throw new InvalidOperationException("Redis does not belong to the requested Drop integration slot.");
        }

        await using var leaseCheck = _master.CreateCommand();
        leaseCheck.CommandText = """
            SELECT CASE WHEN DB_NAME() = N'master'
                AND CONVERT(nvarchar(128), SERVERPROPERTY('MachineName')) = @host
                AND APPLOCK_MODE(N'public', @resource, N'Session') = N'Exclusive'
                THEN 1 ELSE 0 END;
            """;
        leaseCheck.Parameters.AddWithValue("@host", _sqlHost);
        leaseCheck.Parameters.AddWithValue("@resource", LockName);
        if (await leaseCheck.ExecuteScalarAsync(ct) is not 1)
        {
            throw new InvalidOperationException("The Drop integration SQL lease was lost.");
        }
    }

    public ValueTask DisposeAsync() => _master.DisposeAsync();
}
#endif
