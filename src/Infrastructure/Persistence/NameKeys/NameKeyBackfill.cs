using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.NameKeys;

internal enum NameKeyTable
{
    MemberOrchards,
    Zones,
    PlantingRows,
    FruitTypes,
    Varieties,
}

internal sealed record StoredName(Guid Id, Guid? ParentId, string Name, byte[]? Key, byte[] Version);

internal sealed record NameKeyScan(NameKeyTable Table, long Scanned, long Missing, long Stale, long Invalid, long Empty, long CollisionGroups);

internal sealed record NameKeyRepair(long Updated, long CasMisses, long Unresolved);

// Kept out of startup and DI. Reconciliation is authoritative only under a separately established writer fence.
internal sealed class NameKeyBackfill(ApplicationDbContext context)
{
    private const int MaxBatchSize = 1000;
    private const int MaxCasAttempts = 3;
    private const int MaxKeySize = 1683;
    private const string Stage = "#NameKeyV1Expected";

    internal async Task<NameKeyRepair> RunAsync(int batchSize, CancellationToken ct)
    {
        CheckBatchSize(batchSize);
        RequireAutocommit();
        await context.Database.OpenConnectionAsync(ct);
        try
        {
            long updated = 0, misses = 0, unresolved = 0;
            foreach (var table in Enum.GetValues<NameKeyTable>())
            {
                var columns = Mapping.For(table);
                Guid? after = null;
                while (true)
                {
                    var rows = await ReadBatchAsync(columns, after, batchSize, ct);
                    if (rows.Count == 0) { break; }
                    foreach (var row in rows)
                    {
                        var result = await RepairRowAsync(columns, row, ct);
                        updated += result.Updated;
                        misses += result.CasMisses;
                        unresolved += result.Unresolved;
                    }
                    after = rows[^1].Id;
                }
            }
            return new(updated, misses, unresolved);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    internal async Task<NameKeyRepair> RepairAsync(NameKeyTable table, StoredName row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(row);
        var columns = Mapping.For(table);
        RequireAutocommit();
        await context.Database.OpenConnectionAsync(ct);
        try
        {
            return await RepairRowAsync(columns, row, ct);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    internal async Task<IReadOnlyList<NameKeyScan>> ReconcileAsync(int batchSize, CancellationToken ct)
    {
        CheckBatchSize(batchSize);
        await context.Database.OpenConnectionAsync(ct);
        try
        {
            // Retain only one client batch; SQL groups the expected keys, including rows with missing/stale stored keys.
            await ExecuteAsync("CREATE TABLE " + Stage + " (ScopeId uniqueidentifier NULL, NameKey varbinary(1683) NOT NULL);", ct);
            try
            {
                var scans = new List<NameKeyScan>();
                foreach (var table in Enum.GetValues<NameKeyTable>())
                {
                    scans.Add(await ReconcileTableAsync(table, batchSize, ct));
                    await ExecuteAsync("TRUNCATE TABLE " + Stage + ";", ct);
                }
                return scans;
            }
            finally
            {
                await ExecuteAsync("DROP TABLE " + Stage + ";", CancellationToken.None);
            }
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private async Task<NameKeyScan> ReconcileTableAsync(NameKeyTable table, int batchSize, CancellationToken ct)
    {
        var columns = Mapping.For(table);
        long scanned = 0, missing = 0, stale = 0, invalid = 0, empty = 0;
        Guid? after = null;
        using var stageRows = new DataTable();
        stageRows.Columns.Add("ScopeId", typeof(Guid));
        stageRows.Columns.Add("NameKey", typeof(byte[]));
        using var bulkCopy = new SqlBulkCopy((SqlConnection)context.Database.GetDbConnection(), SqlBulkCopyOptions.Default,
            (SqlTransaction?)context.Database.CurrentTransaction?.GetDbTransaction())
        {
            DestinationTableName = Stage,
        };
        while (true)
        {
            var rows = await ReadBatchAsync(columns, after, batchSize, ct);
            if (rows.Count == 0) { break; }
            scanned += rows.Count;
            foreach (var row in rows)
            {
                var expected = EncodeOrNull(row.Name);
                if (expected is null) { invalid++; continue; }
                if (expected.Length == 1) { empty++; continue; }
                if (row.Key is null) { missing++; }
                else if (!expected.AsSpan().SequenceEqual(row.Key)) { stale++; }
                stageRows.Rows.Add(row.ParentId, expected);
            }
            if (stageRows.Rows.Count > 0)
            {
                await bulkCopy.WriteToServerAsync(stageRows, ct);
                stageRows.Clear();
            }
            after = rows[^1].Id;
        }

        await using var command = CreateCommand();
        command.CommandText = "SELECT COUNT_BIG(*) FROM (SELECT 1 AS Collision FROM " + Stage
            + " GROUP BY ScopeId, NameKey HAVING COUNT_BIG(*) > 1) AS Collisions;";
        var groups = (long)(await command.ExecuteScalarAsync(ct))!;
        return new(table, scanned, missing, stale, invalid, empty, groups);
    }

    private async Task<NameKeyRepair> RepairRowAsync(Mapping columns, StoredName initial, CancellationToken ct)
    {
        var row = initial;
        var misses = 0;
        while (true)
        {
            var expected = EncodeOrNull(row.Name);
            if (expected is null || expected.Length == 1) { return new(0, misses, 1); }
            if (row.Key is not null && expected.AsSpan().SequenceEqual(row.Key)) { return new(0, misses, 0); }
            if (misses == MaxCasAttempts) { return new(0, misses, 1); }

            await using var update = CreateCommand();
            update.CommandText = $"UPDATE {columns.Table} SET [NormalizedNameKey] = @key WHERE [Id] = @id AND [RowVersion] = @version; SELECT @@ROWCOUNT;";
            update.Parameters.Add(new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = row.Id });
            update.Parameters.Add(new SqlParameter("@version", SqlDbType.Binary, 8) { Value = row.Version });
            update.Parameters.Add(new SqlParameter("@key", SqlDbType.VarBinary, MaxKeySize) { Value = expected });
            if (await update.ExecuteScalarAsync(ct) is 1) { return new(1, misses, 0); }

            misses++;
            await using var lookup = CreateCommand();
            lookup.CommandText = $"SELECT {columns.Projection} FROM {columns.Table} WHERE [Id] = @id;";
            lookup.Parameters.Add(new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = row.Id });
            await using var reader = await lookup.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) { return new(0, misses, 0); }
            row = ReadRow(reader);
        }
    }

    private async Task<List<StoredName>> ReadBatchAsync(Mapping columns, Guid? after, int batchSize, CancellationToken ct)
    {
        await using var command = CreateCommand();
        // Use SQL's uniqueidentifier comparison both for the cursor and for ORDER BY.
        command.CommandText = after is null
            ? $"SELECT TOP (@batch) {columns.Projection} FROM {columns.Table} ORDER BY [Id];"
            : $"SELECT TOP (@batch) {columns.Projection} FROM {columns.Table} WHERE [Id] > @after ORDER BY [Id];";
        command.Parameters.Add(new SqlParameter("@batch", SqlDbType.Int) { Value = batchSize });
        if (after is Guid id)
        {
            command.Parameters.Add(new SqlParameter("@after", SqlDbType.UniqueIdentifier) { Value = id });
        }
        var rows = new List<StoredName>(batchSize);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) { rows.Add(ReadRow(reader)); }
        return rows;
    }

    private static StoredName ReadRow(SqlDataReader reader) => new(reader.GetGuid(0),
        reader.IsDBNull(1) ? null : reader.GetGuid(1), reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetFieldValue<byte[]>(3), reader.GetFieldValue<byte[]>(4));

    private async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        await using var command = CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }

    private SqlCommand CreateCommand()
    {
        var command = ((SqlConnection)context.Database.GetDbConnection()).CreateCommand();
        command.Transaction = (SqlTransaction?)context.Database.CurrentTransaction?.GetDbTransaction();
        if (context.Database.GetCommandTimeout() is int timeout) { command.CommandTimeout = timeout; }
        return command;
    }

    private void RequireAutocommit()
    {
        if (context.Database.CurrentTransaction is not null || System.Transactions.Transaction.Current is not null)
        {
            throw new InvalidOperationException("Backfill must reread CAS misses outside a caller transaction.");
        }
    }

    private static byte[]? EncodeOrNull(string name)
    {
        try
        {
            var key = NormalizedNameKey.Encode(name);
            return key.Length <= MaxKeySize ? key : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static void CheckBatchSize(int batchSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, MaxBatchSize);
    }

    // SQL identifiers are exclusively drawn from this closed mapping, never from a caller or stored data.
    private sealed record Mapping(string Table, string Name, string Scope)
    {
        internal string Projection => $"[Id], {Scope}, {Name}, [NormalizedNameKey], [RowVersion]";

        internal static Mapping For(NameKeyTable table) => table switch
        {
            NameKeyTable.MemberOrchards => new("[dbo].[MemberOrchards]", "[OrchardName]", "CAST(NULL AS uniqueidentifier)"),
            NameKeyTable.Zones => new("[dbo].[Zones]", "[ZoneName]", "[MemberOrchardId]"),
            NameKeyTable.PlantingRows => new("[dbo].[PlantingRows]", "[RowName]", "[ZoneId]"),
            NameKeyTable.FruitTypes => new("[dbo].[FruitTypes]", "[Name]", "CAST(NULL AS uniqueidentifier)"),
            NameKeyTable.Varieties => new("[dbo].[Varieties]", "[Name]", "[FruitTypeId]"),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };
    }
}
