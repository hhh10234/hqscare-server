using System.Data;
using Microsoft.Data.SqlClient;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

internal static class CatalogCodeDropRetainedData
{
    private static readonly (string Table, string? LegacyColumn)[] Targets =
    [
        ("MemberOrchards", "OrchardCode"), ("Zones", "ZoneCode"), ("PlantingRows", "RowCode"),
        ("FruitTypes", "Code"), ("Varieties", "Code"), ("ChangeHistories", null), ("Units", null),
        ("PlantPositions", null), ("InputHandovers", null), ("DeliveryLots", null), ("OutputContracts", null),
        ("OrchardSupplyRequests", null), ("SupplierDeliveries", null),
    ];

    // The future Drop harness owns the populated synthetic database, fence and release package.
    // Capture twice on that database (before DDL and after commit, before smoke writes).
    internal static async Task<Dictionary<string, TableSnapshot>> CaptureAsync(SqlConnection connection, CancellationToken ct)
    {
        if (connection.State != ConnectionState.Open)
        {
            throw new InvalidOperationException("Snapshot capture requires an open connection owned by the isolated Drop harness.");
        }

        var snapshot = new Dictionary<string, TableSnapshot>(StringComparer.Ordinal);
        using var identifiers = new SqlCommandBuilder();
        foreach (var (table, legacyColumn) in Targets)
        {
            var columns = await ReadRetainedColumnsAsync(connection, table, legacyColumn, ct);
            var projection = string.Join(", ", columns.Select(column =>
            {
                var identifier = identifiers.QuoteIdentifier(column);
                // Native spatial serialization preserves SRID and ordinates; no display-text or collation comparisons.
                return $"CONVERT(varbinary(max), {identifier})";
            }));
            var rows = new Dictionary<Guid, byte[]?[]>();
            await using var query = connection.CreateCommand();
            query.CommandText = $"SELECT [Id], {projection} FROM [dbo].{identifiers.QuoteIdentifier(table)};";
            await using var reader = await query.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var values = new byte[]?[columns.Length];
                for (var i = 0; i < columns.Length; i++)
                {
                    var ordinal = i + 1;
                    values[i] = await reader.IsDBNullAsync(ordinal, ct)
                        ? null : await reader.GetFieldValueAsync<byte[]>(ordinal, ct);
                }

                rows.Add(reader.GetGuid(0), values);
            }

            snapshot.Add(table, new TableSnapshot(columns, rows));
        }

        return snapshot;
    }

    internal static string[] FindDifferences(
        IReadOnlyDictionary<string, TableSnapshot> before, IReadOnlyDictionary<string, TableSnapshot> after)
    {
        var differences = new List<string>();
        foreach (var (table, rowsBefore) in before)
        {
            if (!after.TryGetValue(table, out var rowsAfter))
            {
                differences.Add($"Missing table: {table}.");
                continue;
            }

            if (!rowsBefore.Columns.SequenceEqual(rowsAfter.Columns, StringComparer.Ordinal))
            {
                differences.Add($"Retained columns changed: {table}.");
                continue;
            }

            foreach (var (id, expected) in rowsBefore.Rows)
            {
                if (!rowsAfter.Rows.TryGetValue(id, out var actual))
                {
                    differences.Add($"Missing row: {table}/{id:D}.");
                    continue;
                }

                for (var i = 0; i < rowsBefore.Columns.Length; i++)
                {
                    if (!EqualBytes(expected[i], actual[i]))
                    {
                        differences.Add($"Value changed: {table}/{id:D}/{rowsBefore.Columns[i]}.");
                    }
                }
            }

            foreach (var id in rowsAfter.Rows.Keys.Except(rowsBefore.Rows.Keys))
            {
                differences.Add($"Unexpected row: {table}/{id:D}.");
            }
        }

        foreach (var table in after.Keys.Except(before.Keys, StringComparer.Ordinal))
        {
            differences.Add($"Unexpected table: {table}.");
        }

        return [.. differences];
    }

    private static bool EqualBytes(byte[]? expected, byte[]? actual) =>
        expected is null ? actual is null : actual is not null && expected.AsSpan().SequenceEqual(actual);

    private static async Task<string[]> ReadRetainedColumnsAsync(
        SqlConnection connection, string table, string? legacyColumn, CancellationToken ct)
    {
        await using var query = connection.CreateCommand();
        query.CommandText = """
            SELECT c.name FROM sys.columns AS c
            INNER JOIN sys.tables AS t ON t.object_id = c.object_id
            INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            WHERE s.name = N'dbo' AND t.name = @table;
            """;
        query.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = table;
        await using var reader = await query.ExecuteReaderAsync(ct);
        var columns = new List<string>();
        var hasId = false;
        while (await reader.ReadAsync(ct))
        {
            var name = reader.GetString(0);
            if (name == "Id")
            {
                hasId = true;
            }
            else if (name != legacyColumn)
            {
                columns.Add(name);
            }
        }

        if (!hasId || columns.Count == 0)
        {
            throw new InvalidOperationException($"The retained snapshot requires a dbo.{table} table with Id and data columns.");
        }

        columns.Sort(StringComparer.Ordinal);
        return [.. columns];
    }

    internal sealed record TableSnapshot(string[] Columns, IReadOnlyDictionary<Guid, byte[]?[]> Rows);
}
