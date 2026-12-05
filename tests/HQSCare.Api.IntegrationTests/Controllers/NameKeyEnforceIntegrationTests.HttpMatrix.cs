using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class NameKeyEnforceIntegrationTests
{
    private static IEnumerable<TestCaseData> HttpRaceCases()
    {
        foreach (var table in Enum.GetValues<NameKeyTable>())
        {
            foreach (var race in Enum.GetValues<RaceKind>())
            {
                yield return new TestCaseData((int)table, (int)race).SetName($"EnforcedHttp_{table}_{race}");
            }
        }
    }

    [TestCaseSource(nameof(HttpRaceCases))]
    public async Task EnforcedHttp_CompetingRequests_KeepOnlyTheWinnerAndItsAudit(int tableValue, int raceValue)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var table = (NameKeyTable)tableValue;
        var race = (RaceKind)raceValue;
        var shape = HttpShape.For(table);
        var suffix = Guid.NewGuid().ToString("N");
        var name = $"Race {suffix}";
        var competingName = $"RACE  {suffix}";
        Assert.That(NormalizedNameKey.Encode(competingName), Is.EqualTo(NormalizedNameKey.Encode(name)));
        var gate = new CatalogSaveGate(shape, RaceScope.For(table).Index, name, competingName);
        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(gate)));
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var (token, _, _, _, owner) = await first.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        var (_, _, _, _, otherOwner) = await first.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        var actorToken = shape.Spatial ? token : await first.GetAdminTokenAsync(baseFactory);
        first.DefaultRequestHeaders.Authorization = new("Bearer", actorToken);
        second.DefaultRequestHeaders.Authorization = new("Bearer", actorToken);

        await using var db = OpenContext();
        var parents = await SeedHttpParentsAsync(db, table, owner, ct);
        var left = await BuildHttpWriteAsync(db, table, parents, owner, name, race == RaceKind.RenameRename, 0, ct, useOriginalRoute: true);
        var right = await BuildHttpWriteAsync(db, table, parents, otherOwner, competingName, race != RaceKind.CreateCreate, 1, ct, useOriginalRoute: true);
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            var pendingFirst = SendCatalogWriteAsync(first, left, ct);
            Task<HttpResponseMessage> pendingSecond;
            if (shape.Spatial)
            {
                try
                {
                    var winnerSession = await gate.FirstAtSave.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
                    pendingSecond = SendCatalogWriteAsync(second, right, ct);
                    try
                    {
                        await WaitForSpatialCompetitionAsync(db, winnerSession, ct);
                    }
                    catch
                    {
                        gate.Release.SetResult();
                        using var unused = await pendingSecond;
                        throw;
                    }
                }
                catch
                {
                    gate.Release.TrySetResult();
                    using var unused = await pendingFirst;
                    throw;
                }
                gate.Release.SetResult();
            }
            else
            {
                pendingSecond = SendCatalogWriteAsync(second, right, ct);
            }

            var responses = await Task.WhenAll(pendingFirst, pendingSecond);
            using var firstResponse = responses[0];
            using var secondResponse = responses[1];
            Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.Conflict), Is.EqualTo(1),
                $"Expected one conflict, observed {(int)firstResponse.StatusCode}/{(int)secondResponse.StatusCode}.");
            var firstWon = firstResponse.StatusCode != HttpStatusCode.Conflict;
            var success = firstWon ? firstResponse : secondResponse;
            var winningWrite = firstWon ? left : right;
            Assert.That(success.StatusCode, Is.EqualTo(winningWrite.Id.HasValue ? HttpStatusCode.OK : HttpStatusCode.Created));
            var winnerId = winningWrite.Id ?? (await success.Content.ReadFromJsonAsync<CreatedCatalogRow>(ct))!.Id;
            var rejected = firstWon ? secondResponse : firstResponse;
            var candidates = gate.Candidates.ToArray();
            Assert.That(candidates, Has.Length.EqualTo(2));
            var loserId = candidates.Single(c => c.Id != winnerId).Id;
            var losingWrite = firstWon ? right : left;
            var histories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityType == shape.Entity.Name &&
                (h.EntityId == loserId || h.EntityId == winnerId)).Select(h => h.EntityId).ToArrayAsync(ct);
            var persistedWinner = await db.FindAsync(shape.Entity, [winnerId], ct);
            var persistedLoser = await db.FindAsync(shape.Entity, [loserId], ct);
            Assert.That(persistedWinner, Is.Not.Null);
            Assert.That(db.Entry(persistedWinner!).Property(shape.NameProperty).CurrentValue, Is.EqualTo(winningWrite.Name));
            if (losingWrite.Id.HasValue)
            {
                Assert.That(persistedLoser, Is.Not.Null);
                var entry = db.Entry(persistedLoser!);
                Assert.That(entry.Property(shape.NameProperty).CurrentValue, Is.EqualTo(losingWrite.SeedName));
                Assert.That(Convert.ToBase64String((byte[])entry.Property("RowVersion").CurrentValue!), Is.EqualTo(losingWrite.Version));
            }
            else
            {
                Assert.That(persistedLoser, Is.Null);
            }
            var payload = await rejected.Content.ReadAsStringAsync(ct);
            using var problem = JsonDocument.Parse(payload);
            var successPayload = await success.Content.ReadAsStringAsync(ct);
            if (!winningWrite.Id.HasValue)
            {
                Assert.That(success.Headers.Location?.OriginalString, Does.EndWith(winnerId.ToString()));
            }
            if (!string.IsNullOrEmpty(successPayload))
            {
                using var receipt = JsonDocument.Parse(successPayload);
                Assert.That(receipt.RootElement.TryGetProperty(JsonNamingPolicy.CamelCase.ConvertName(shape.CodeProperty), out _), Is.False);
            }
            Assert.Multiple(() =>
            {
                Assert.That(gate.TargetViolations, Is.EqualTo(1));
                Assert.That(candidates.All(c => !successPayload.Contains(c.Code, StringComparison.OrdinalIgnoreCase)), Is.True);
                Assert.That(histories, Is.EqualTo(new[] { winnerId }));
                Assert.That(rejected.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
                Assert.That(problem.RootElement.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
                Assert.That(problem.RootElement.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
                Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(409));
                Assert.That(candidates.All(c => !payload.Contains(c.Code, StringComparison.OrdinalIgnoreCase)), Is.True,
                    "Neither generated nor persisted codes may be disclosed, including on rename.");
                Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo($"{shape.Entity.Name}.NameAlreadyExists"));
            });
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

    private static async Task WaitForSpatialCompetitionAsync(ApplicationDbContext db, int winnerSession, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
        do
        {
            var blocked = await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM sys.dm_exec_requests AS r
                WHERE r.blocking_session_id = {winnerSession} AND EXISTS (
                    SELECT 1 FROM sys.dm_tran_locks AS l WHERE l.request_session_id = r.session_id
                    AND l.resource_type = 'APPLICATION' AND l.request_status = 'WAIT')
                """).SingleAsync(deadline.Token);
            if (blocked == 1)
            {
                return;
            }
        }
        while (await timer.WaitForNextTickAsync(deadline.Token));
    }

    private static async Task<RaceParents> SeedHttpParentsAsync(ApplicationDbContext db, NameKeyTable table, Guid owner, CancellationToken ct)
    {
        var tag = Guid.NewGuid().ToString("N");
        var orchard = MemberOrchard.Create($"Parent {tag}", "Address", ownerId: owner);
        var zone = Zone.Create(orchard.Id, $"Parent {tag}", CatalogPolygon(0));
        var fruit = FruitType.Create($"Parent {tag}");
        if (table is NameKeyTable.Zones or NameKeyTable.PlantingRows)
        {
            orchard.UpdateBoundary(CatalogGeometry.CreatePolygon([new(105, 10), new(106, 10), new(106, 11), new(105, 11), new(105, 10)]));
            await AddCatalogSeedAsync(db, orchard, "OrchardCode", ct);
            if (table == NameKeyTable.PlantingRows)
            {
                await AddCatalogSeedAsync(db, zone, "ZoneCode", ct);
            }
        }
        if (table == NameKeyTable.Varieties)
        {
            await AddCatalogSeedAsync(db, fruit, "Code", ct);
        }
        return new(orchard.Id, zone.Id, fruit.Id);
    }

    private static async Task<CatalogWrite> BuildHttpWriteAsync(ApplicationDbContext db, NameKeyTable table, RaceParents parents,
        Guid owner, string name, bool rename, int position, CancellationToken ct, string? code = null, string? requestVersion = null,
        bool useOriginalRoute = false)
    {
        var seedName = $"Seed {Guid.NewGuid():N}";
        var polygon = CatalogPolygon(position);
        var polygonBody = new { Type = "Polygon", Coordinates = new[] { polygon.Coordinates.Select(c => new[] { c.X, c.Y }).ToArray() } };
        var line = CatalogGeometry.CreateLineString([new(105.02, 10.02 + position * 0.02), new(105.08, 10.08 + position * 0.02)]);
        var lineBody = new { Type = "LineString", Coordinates = line.Coordinates.Select(c => new[] { c.X, c.Y }).ToArray() };
        var zones = $"/api/orchards/{parents.Orchard}/zones";
        var rows = $"{zones}/{parents.Zone}/rows";
        if (!rename)
        {
            return table switch
            {
                NameKeyTable.MemberOrchards when code is not null => new("/api/member-orchards-register", new { OrchardName = name, Address = "Address", TargetOwnerId = owner, OrchardCode = code }, name),
                NameKeyTable.MemberOrchards => new("/api/member-orchards-register", new { OrchardName = name, Address = "Address", TargetOwnerId = owner }, name),
                NameKeyTable.Zones when code is not null => new(zones, new { ZoneName = name, ZonePolygon = polygonBody, ZoneCode = code }, name),
                NameKeyTable.Zones => new(zones, new { ZoneName = name, ZonePolygon = polygonBody }, name),
                NameKeyTable.PlantingRows when useOriginalRoute && code is null => new(rows, new { RowName = name, RowLineGeometry = lineBody }, name),
                NameKeyTable.FruitTypes when useOriginalRoute && code is null => new("/api/fruit-types", new { Name = name }, name),
                NameKeyTable.Varieties when useOriginalRoute && code is null => new("/api/varieties", new { Name = name, FruitTypeId = parents.Fruit }, name),
                NameKeyTable.PlantingRows when code is not null => new(rows, new { RowCode = code, RowName = name, RowLineGeometry = lineBody }, name),
                NameKeyTable.PlantingRows => new($"{rows}/by-name", new { RowName = name, RowLineGeometry = lineBody }, name),
                NameKeyTable.FruitTypes when code is not null => new("/api/fruit-types", new { Code = code, Name = name }, name),
                NameKeyTable.Varieties when code is not null => new("/api/varieties", new { Code = code, Name = name, FruitTypeId = parents.Fruit }, name),
                NameKeyTable.FruitTypes => new("/api/fruit-types/by-name", new { Name = name }, name),
                NameKeyTable.Varieties => new("/api/varieties/by-name", new { Name = name, FruitTypeId = parents.Fruit }, name),
                _ => throw new ArgumentOutOfRangeException(nameof(table)),
            };
        }

        var shape = HttpShape.For(table);
        switch (table)
        {
            case NameKeyTable.MemberOrchards:
                var orchard = MemberOrchard.Create(seedName, "Address", ownerId: owner);
                var orchardVersion = await AddCatalogSeedAsync(db, orchard, shape.CodeProperty, ct);
                return new($"/api/member-orchards/{orchard.Id}", new { OrchardName = name, Address = "Address", RowVersion = requestVersion ?? orchardVersion }, name, orchard.Id, seedName, orchardVersion);
            case NameKeyTable.Zones:
                var zone = Zone.Create(parents.Orchard, seedName, polygon);
                var zoneVersion = await AddCatalogSeedAsync(db, zone, shape.CodeProperty, ct);
                return new($"{zones}/{zone.Id}", new { ZoneName = name, ZonePolygon = polygonBody, RowVersion = requestVersion ?? zoneVersion }, name, zone.Id, seedName, zoneVersion);
            case NameKeyTable.PlantingRows:
                var row = PlantingRow.Create(parents.Zone, seedName, line);
                var rowVersion = await AddCatalogSeedAsync(db, row, shape.CodeProperty, ct);
                return new($"{rows}/{row.Id}", new { RowName = name, RowLineGeometry = lineBody, RowVersion = requestVersion ?? rowVersion }, name, row.Id, seedName, rowVersion);
            case NameKeyTable.FruitTypes:
                var fruit = FruitType.Create(seedName);
                var fruitVersion = await AddCatalogSeedAsync(db, fruit, shape.CodeProperty, ct);
                return new($"/api/fruit-types/{fruit.Id}", new { Name = name, RowVersion = requestVersion ?? fruitVersion }, name, fruit.Id, seedName, fruitVersion);
            case NameKeyTable.Varieties:
                var variety = Variety.Create(parents.Fruit, seedName);
                var varietyVersion = await AddCatalogSeedAsync(db, variety, shape.CodeProperty, ct);
                return new($"/api/varieties/{variety.Id}", new { Name = name, RowVersion = requestVersion ?? varietyVersion }, name, variety.Id, seedName, varietyVersion);
            default:
                throw new ArgumentOutOfRangeException(nameof(table));
        }
    }

    private static Polygon CatalogPolygon(int position)
    {
        var x = 105 + position * 0.3;
        return CatalogGeometry.CreatePolygon([new(x, 10), new(x + 0.2, 10), new(x + 0.2, 10.2), new(x, 10.2), new(x, 10)]);
    }

    private static async Task<string> AddCatalogSeedAsync(ApplicationDbContext db, object entity, string codeProperty, CancellationToken ct)
    {
        var entry = await db.AddAsync(entity, ct);
#if NAME_KEY_DROP
        Assert.That(entry.Metadata.FindProperty(codeProperty), Is.Null);
#else
        entry.Property(codeProperty).CurrentValue = $"HM-{Guid.NewGuid():N}"[..20];
#endif
        await db.SaveChangesAsync(ct);
        var version = Convert.ToBase64String((byte[])entry.Property("RowVersion").CurrentValue!);
        db.ChangeTracker.Clear();
        return version;
    }

    private static Task<HttpResponseMessage> SendCatalogWriteAsync(HttpClient client, CatalogWrite request, CancellationToken ct) =>
        request.Id.HasValue ? client.PutAsJsonAsync(request.Path, request.Body, ct) : client.PostAsJsonAsync(request.Path, request.Body, ct);

    private sealed record CreatedCatalogRow(Guid Id);
    private sealed record CatalogWrite(string Path, object Body, string Name, Guid? Id = null, string? SeedName = null, string? Version = null);

    private sealed record HttpShape(Type Entity, string NameProperty, string CodeProperty, bool Spatial = false)
    {
        internal static HttpShape For(NameKeyTable table) => table switch
        {
            NameKeyTable.MemberOrchards => new(typeof(MemberOrchard), nameof(MemberOrchard.OrchardName), "OrchardCode"),
            NameKeyTable.Zones => new(typeof(Zone), nameof(Zone.ZoneName), "ZoneCode", true),
            NameKeyTable.PlantingRows => new(typeof(PlantingRow), nameof(PlantingRow.RowName), "RowCode", true),
            NameKeyTable.FruitTypes => new(typeof(FruitType), nameof(FruitType.Name), "Code"),
            NameKeyTable.Varieties => new(typeof(Variety), nameof(Variety.Name), "Code"),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };
    }

    private sealed class CatalogSaveGate(HttpShape shape, string index, string first, string second, string? codeIndex = null) : SaveChangesInterceptor
    {
        private int _arrivals;
        private int _targetViolations;
        private int _codeViolations;
        internal TaskCompletionSource<int> FirstAtSave { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ConcurrentQueue<(Guid Id, string Code)> Candidates { get; } = new();
        internal int TargetViolations => Volatile.Read(ref _targetViolations);
        internal int CodeViolations => Volatile.Read(ref _codeViolations);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not ApplicationDbContext db)
            {
                return result;
            }
            var entry = db.ChangeTracker.Entries().SingleOrDefault(e => e.Entity.GetType() == shape.Entity &&
                e.State is EntityState.Added or EntityState.Modified && e.Property(shape.NameProperty).CurrentValue is string name &&
                (name == first || name == second));
            if (entry is null)
            {
                return result;
            }
            Candidates.Enqueue(((Guid)entry.Property("Id").CurrentValue!, (string)entry.Property(shape.CodeProperty).CurrentValue!));
            if (shape.Spatial)
            {
                if (string.Equals((string?)entry.Property(shape.NameProperty).CurrentValue, first, StringComparison.Ordinal))
                {
                    FirstAtSave.SetResult(((SqlConnection)db.Database.GetDbConnection()).ServerProcessId);
                    await Release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
                }
            }
            else
            {
                if (Interlocked.Increment(ref _arrivals) == 2)
                {
                    Release.SetResult();
                }
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            return result;
        }

        public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            if (eventData.Exception is DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } error })
            {
                if (error.Message.Contains($"'{index}'", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref _targetViolations);
                }
                if (codeIndex is not null && error.Message.Contains($"'{codeIndex}'", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref _codeViolations);
                }
            }
            return base.SaveChangesFailedAsync(eventData, cancellationToken);
        }
    }
}
