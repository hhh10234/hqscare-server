using System.Data;
using System.Data.SqlTypes;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class NameKeyEnforceIntegrationTests
{
    private static readonly GeometryFactory CatalogGeometry = new(new PrecisionModel(), 4326);

    [Test]
    public async Task TargetIndexes_WithConcurrentCatalogWrites_CommitOneWinnerAndRollbackTheOtherAudit()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = OpenContext();
        var first = await SeedRaceParentsAsync(db, ct);
        var second = await SeedRaceParentsAsync(db, ct);
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            foreach (var table in Enum.GetValues<NameKeyTable>())
            {
                foreach (var race in Enum.GetValues<RaceKind>())
                {
                    await VerifyRaceAsync(db, RaceScope.For(table), race, first, second, ct);
                }
            }
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

    private static async Task VerifyRaceAsync(ApplicationDbContext db, RaceScope scope, RaceKind race,
        RaceParents first, RaceParents second, CancellationToken ct)
    {
        var winner = Guid.NewGuid();
        var loser = Guid.NewGuid();
        var winnerSeed = $"Winner seed {winner:N}";
        var loserSeed = $"Loser seed {loser:N}";
        var suffix = Guid.NewGuid();
        var winnerName = $"Race {suffix:N}";
        var loserName = $"RACE  {suffix:N}";
        var key = NormalizedNameKey.Encode(winnerName);
        Assert.That(NormalizedNameKey.Encode(loserName), Is.EqualTo(key));
        var parent = scope.Parent(first);

        await using var leftContext = OpenContext();
        await using var rightContext = OpenContext();
        await leftContext.Database.OpenConnectionAsync(ct);
        await rightContext.Database.OpenConnectionAsync(ct);
        var left = (SqlConnection)leftContext.Database.GetDbConnection();
        var right = (SqlConnection)rightContext.Database.GetDbConnection();
        // Rights are never broadened for the fixture; the disposable server exposes its own blocking-session metadata.
        var label = $"{scope.Table}/{race}";
        if (race == RaceKind.RenameRename)
        {
            await WriteSqlAsync(left, null, scope, winner, parent, winnerSeed, false, ct);
        }
        if (race != RaceKind.CreateCreate)
        {
            await WriteSqlAsync(right, null, scope, loser, parent, loserSeed, false, ct);
        }

        await using (var winnerTx = (SqlTransaction)await left.BeginTransactionAsync(ct))
        await using (var loserTx = (SqlTransaction)await right.BeginTransactionAsync(ct))
        {
            await AddRaceAuditAsync(left, winnerTx, scope, winner, race == RaceKind.RenameRename, ct);
            await AddRaceAuditAsync(right, loserTx, scope, loser, race != RaceKind.CreateCreate, ct);
            await WriteSqlAsync(left, winnerTx, scope, winner, parent, winnerName, race == RaceKind.RenameRename, ct);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            var pending = WriteSqlAsync(right, loserTx, scope, loser, parent, loserName, race != RaceKind.CreateCreate, deadline.Token);
            try
            {
                await WaitForBlockedWriterAsync(db, left.ServerProcessId, right.ServerProcessId, deadline.Token);
                await winnerTx.CommitAsync(ct);
                try
                {
                    await pending;
                    Assert.Fail($"Both catalog writers succeeded for {label}.");
                }
                catch (SqlException error)
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(error.Number, Is.EqualTo(2601).Or.EqualTo(2627), label);
                        Assert.That(error.Message, Does.Contain($"'{scope.Index}'"), label);
                    });
                }
            }
            finally
            {
                await deadline.CancelAsync();
                if (!pending.IsCompletedSuccessfully)
                {
                    try { await pending; }
                    catch (SqlException) { }
                    catch (OperationCanceledException) { }
                }
                await loserTx.RollbackAsync(CancellationToken.None);
            }
        }

        var audit = await db.Database.SqlQuery<Guid>($"""
            SELECT EntityId AS [Value] FROM dbo.ChangeHistories WHERE EntityId IN ({winner}, {loser});
            """).ToArrayAsync(ct);
        Assert.That(audit, Is.EqualTo(new[] { winner }), label);
        Assert.That(await ReadNameAsync(left, scope, winner, ct), Is.EqualTo(winnerName), label);
        Assert.That(await ReadNameAsync(left, scope, loser, ct), Is.EqualTo(race == RaceKind.CreateCreate ? null : loserSeed), label);

        if (scope.Parent(second) is Guid other && parent != other)
        {
            var otherId = Guid.NewGuid();
            await WriteSqlAsync(left, null, scope, otherId, other, loserName, false, ct);
            Assert.That(await ReadNameAsync(left, scope, otherId, ct), Is.EqualTo(loserName), label);
        }
    }

    private static async Task WaitForBlockedWriterAsync(ApplicationDbContext db, int winner, int loser, CancellationToken ct)
    {
        using var ticks = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
        do
        {
            var blockers = await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM sys.dm_exec_requests WHERE session_id = {loser} AND blocking_session_id = {winner}
                """).SingleAsync(ct);
            if (blockers == 1) { return; }
        }
        while (await ticks.WaitForNextTickAsync(ct));
    }

    private static async Task WriteSqlAsync(SqlConnection connection, SqlTransaction? transaction, RaceScope scope, Guid id,
        Guid? parent, string name, bool rename, CancellationToken ct, string? code = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = rename
            ? $"UPDATE {scope.Table} SET {scope.Name} = @name, NormalizedNameKey = @key WHERE Id = @id;"
            : scope.Insert;
        command.Parameters.Add(new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = id });
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 150) { Value = name });
        command.Parameters.Add(new SqlParameter("@key", SqlDbType.VarBinary, 1683) { Value = NormalizedNameKey.Encode(name) });
        command.Parameters.Add(new SqlParameter("@code", SqlDbType.VarChar, 20) { Value = code ?? $"RK-{id:N}"[..20] });
        command.Parameters.Add(new SqlParameter("@parent", SqlDbType.UniqueIdentifier) { Value = parent is Guid value ? new SqlGuid(value) : SqlGuid.Null });
        Assert.That(await command.ExecuteNonQueryAsync(ct), Is.EqualTo(1));
    }

    private static async Task AddRaceAuditAsync(SqlConnection connection, SqlTransaction transaction, RaceScope scope, Guid id,
        bool rename, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT dbo.ChangeHistories(Id, EntityType, EntityId, Action, ActorType, ChangedAt)
            VALUES (NEWID(), @type, @id, @action, 'BackgroundJob', '2026-11-29T00:00:00+00:00');
            """;
        command.Parameters.Add(new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = id });
        command.Parameters.Add(new SqlParameter("@type", SqlDbType.VarChar, 50) { Value = scope.Table });
        command.Parameters.Add(new SqlParameter("@action", SqlDbType.VarChar, 20) { Value = rename ? "Update" : "Create" });
        Assert.That(await command.ExecuteNonQueryAsync(ct), Is.EqualTo(1));
    }

    private static async Task<string?> ReadNameAsync(SqlConnection connection, RaceScope scope, Guid id, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {scope.Name} FROM {scope.Table} WHERE Id = @id;";
        command.Parameters.Add(new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = id });
        return (string?)await command.ExecuteScalarAsync(ct);
    }

    private static async Task<RaceParents> SeedRaceParentsAsync(ApplicationDbContext db, CancellationToken ct)
    {
        var code = $"P-{Guid.NewGuid():N}"[..20];
        var orchard = MemberOrchard.Create($"Parent orchard {code}", "Address");
        var zone = Zone.Create(orchard.Id, $"Parent zone {code}",
            CatalogGeometry.CreatePolygon([new(105, 10), new(106, 10), new(106, 11), new(105, 11), new(105, 10)]));
        await db.AddRangeAsync([orchard, zone], ct);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = code;
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = code;
        await db.SaveChangesAsync(ct);
        var fruit = await AddFruitAsync(db, $"Parent fruit {code}", ct);
        return new(orchard.Id, zone.Id, fruit);
    }

    private enum RaceKind { CreateCreate, RenameRename, CreateRename }

    private sealed record RaceParents(Guid Orchard, Guid Zone, Guid Fruit);

    // All SQL identifiers and INSERT statements are closed constants, independent of test data.
    private sealed record RaceScope(string Table, string Name, string Index, string Insert, Func<RaceParents, Guid?> Parent)
    {
        internal static RaceScope For(NameKeyTable table) => table switch
        {
            NameKeyTable.MemberOrchards => new("dbo.MemberOrchards", "OrchardName", "UX_MemberOrchards_NormalizedNameKey", """
                INSERT dbo.MemberOrchards(Id, OrchardCode, OrchardName, Address, NormalizedNameKey)
                VALUES (@id, @code, @name, 'Address', @key);
                """, _ => null),
            NameKeyTable.Zones => new("dbo.Zones", "ZoneName", "UX_Zones_MemberOrchardId_NormalizedNameKey", """
                INSERT dbo.Zones(Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon, NormalizedNameKey)
                VALUES (@id, @parent, @code, @name, geometry::STGeomFromText('POLYGON ((105 10,106 10,106 11,105 11,105 10))', 4326), @key);
                """, parents => parents.Orchard),
            NameKeyTable.PlantingRows => new("dbo.PlantingRows", "RowName", "UX_PlantingRows_ZoneId_NormalizedNameKey", """
                INSERT dbo.PlantingRows(Id, ZoneId, RowCode, RowName, RowLineGeometry, NormalizedNameKey)
                VALUES (@id, @parent, @code, @name, geometry::STGeomFromText('LINESTRING (105.1 10.1,105.2 10.2)', 4326), @key);
                """, parents => parents.Zone),
            NameKeyTable.FruitTypes => new("dbo.FruitTypes", "Name", "UX_FruitTypes_NormalizedNameKey", """
                INSERT dbo.FruitTypes(Id, Code, Name, NormalizedNameKey) VALUES (@id, @code, @name, @key);
                """, _ => null),
            NameKeyTable.Varieties => new("dbo.Varieties", "Name", "UX_Varieties_FruitTypeId_NormalizedNameKey", """
                INSERT dbo.Varieties(Id, FruitTypeId, Code, Name, NormalizedNameKey) VALUES (@id, @parent, @code, @name, @key);
                """, parents => parents.Fruit),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };
    }
}
