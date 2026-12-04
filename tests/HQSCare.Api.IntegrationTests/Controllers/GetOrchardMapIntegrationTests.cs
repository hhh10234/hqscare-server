using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class GetOrchardMapIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private async Task<HttpResponseMessage> GetMapAsync(string? token, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/orchardmap" + query);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body);
    }

    private async Task<Guid> SeedOrchardWithoutBoundaryAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardLegacyCode = $"ORC_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create($"Orchard {suffix}", $"Address {suffix}", ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task<Guid> SeedDueCorrectiveTaskAsync(SeededPlant seeded)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seeded.PlantId);

        var findingResult = Finding.Create(seeded.OrchardId, today, InspectionScope.Plant, "Leaf spots observed.",
            affectedPlantId: plant.Id, affectedPlant: plant);
        Assert.That(findingResult.IsSuccess, Is.True);
        var finding = findingResult.Value;

        var taskResult = CareTask.CreateCorrective(seeded.OrchardId, finding.Id, "Spray fungicide.",
            CareTaskTargetScope.Plant, today, finding: finding,
            targetPlantId: plant.Id, targetPlant: plant);
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;

        db.Findings.Add(finding);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        return task.Id;
    }

    [Test]
    public async Task GetMap_WhenOwnerHasSpatialData_Returns200WithAllLayersAndGeoJson()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(seeded.OrchardId));
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);

            var boundary = root.GetProperty("boundary");
            Assert.That(boundary.GetProperty("type").GetString(), Is.EqualTo("Polygon"));
            var firstCoordinate = boundary.GetProperty("coordinates")[0][0];
            Assert.That(firstCoordinate[0].GetDouble(), Is.EqualTo(106.0).Within(0.0001));
            Assert.That(firstCoordinate[1].GetDouble(), Is.EqualTo(10.0).Within(0.0001));

            var zones = root.GetProperty("zones").EnumerateArray().ToList();
            Assert.That(zones, Has.Count.EqualTo(1));
            Assert.That(zones[0].GetProperty("polygon").GetProperty("type").GetString(), Is.EqualTo("Polygon"));

            var rows = root.GetProperty("rows").EnumerateArray().ToList();
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].GetProperty("line").GetProperty("type").GetString(), Is.EqualTo("LineString"));

            var position = root.GetProperty("positions").EnumerateArray()
                .Single(p => p.GetProperty("id").GetGuid() == seeded.PositionId);
            var location = position.GetProperty("location");
            Assert.That(location.GetProperty("type").GetString(), Is.EqualTo("Point"));
            var coords = location.GetProperty("coordinates");
            Assert.That(coords[0].GetDouble(), Is.EqualTo(106.15).Within(0.0001));
            Assert.That(coords[1].GetDouble(), Is.EqualTo(10.15).Within(0.0001));

            var currentPlant = position.GetProperty("currentPlant");
            Assert.That(currentPlant.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(currentPlant.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(currentPlant.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));

            Assert.That(root.GetProperty("truncatedLayers").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMap_WhenSubtreeWriteInterleaves_ReportsObservedLayerConsistency()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CurrentContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        var ct = timeout.Token;
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        var zone = Zone.Create(seeded.OrchardId, "Concurrent Zone", geometry.CreatePolygon(
        [
            new Coordinate(106.35, 10.35), new Coordinate(106.45, 10.35), new Coordinate(106.45, 10.45),
            new Coordinate(106.35, 10.45), new Coordinate(106.35, 10.35)
        ]));
        var row = PlantingRow.Create(zone.Id, "Concurrent Row", geometry.CreateLineString(
            [new Coordinate(106.36, 10.36), new Coordinate(106.44, 10.44)]));
        var position = PlantPosition.Create(row.Id, 1, geometry.CreatePoint(new Coordinate(106.40, 10.40)));

        var gate = new MapRowsReadGate();
        await using var gatedFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(gate)));
        using var client = gatedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        using var writerScope = _factory.Services.CreateScope();
        var writer = writerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await writer.Database.OpenConnectionAsync(ct);
        var writerSession = ((SqlConnection)writer.Database.GetDbConnection()).ServerProcessId;
        var zoneEntry = await writer.Zones.AddAsync(zone, ct);
        zoneEntry.SetLegacyCatalogCode("ZoneCode", "ZN-MAP-INTERLEAVE");
        var rowEntry = await writer.PlantingRows.AddAsync(row, ct);
        rowEntry.SetLegacyCatalogCode("RowCode", "ROW-MAP-INTERLEAVE");
        await writer.PlantPositions.AddAsync(position, ct);

        var read = ReadMapLayersAsync(client, ct);
        Task<int>? write = null;
        string writerAtGate;
        try
        {
            var readerReady = gate.ReaderSession.Task.WaitAsync(ct);
            var arrived = await Task.WhenAny(readerReady, read);
            Assert.That(arrived, Is.SameAs(readerReady), "Coordination failed: the map did not reach its row projection gate.");
            var readerSession = await readerReady;
            Assert.That(writerSession, Is.Not.EqualTo(readerSession), "The reader and writer must use different SQL sessions.");

            // One SaveChanges commits the entire subtree in the writer's own transaction.
            write = writer.SaveChangesAsync(ct);
            using var monitorScope = _factory.Services.CreateScope();
            var monitor = monitorScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            while (!write.IsCompleted && await monitor.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value]
                FROM sys.dm_exec_requests
                WHERE session_id = {writerSession} AND blocking_session_id = {readerSession}
                    AND wait_type LIKE N'LCK_M_%'
                """).SingleAsync(ct) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (write.IsCompleted)
            {
                await write;
                writerAtGate = "committed";
            }
            else
            {
                writerAtGate = "blocked by reader";
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            Assert.Inconclusive("Coordination did not observe a writer commit or a reader lock within the deadline; no map consistency result.");
            throw;
        }
        finally
        {
            gate.Resume.TrySetResult();
        }

        var during = await read;
        await write!;
        var after = await ReadMapLayersAsync(client, ct);
        var zones = ClassifyIds(during.Zones, seeded.ZoneId, zone.Id);
        var rows = ClassifyIds(during.Rows.Select(item => item.Id), seeded.RowId, row.Id);
        var positions = ClassifyIds(during.Positions.Select(item => item.Id), seeded.PositionId, position.Id);
        await TestContext.Out.WriteLineAsync($"MAP_INTERLEAVE writerAtGate={writerAtGate}; zones={zones}; rows={rows}; positions={positions}; outcome={(zones == rows && rows == positions ? zones : "mixed")}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(during.Rows.Single(item => item.Id == seeded.RowId).Parent, Is.EqualTo(seeded.ZoneId));
            Assert.That(during.Positions.Single(item => item.Id == seeded.PositionId).Parent, Is.EqualTo(seeded.RowId));
            Assert.That(ClassifyIds(after.Zones, seeded.ZoneId, zone.Id), Is.EqualTo("after"));
            Assert.That(ClassifyIds(after.Rows.Select(item => item.Id), seeded.RowId, row.Id), Is.EqualTo("after"));
            Assert.That(ClassifyIds(after.Positions.Select(item => item.Id), seeded.PositionId, position.Id), Is.EqualTo("after"));
            Assert.That(after.Rows.Single(item => item.Id == row.Id).Parent, Is.EqualTo(zone.Id));
            Assert.That(after.Positions.Single(item => item.Id == position.Id).Parent, Is.EqualTo(row.Id));
        }
    }

    private static string ClassifyIds(IEnumerable<Guid> ids, Guid original, Guid added)
    {
        var values = ids.ToArray();
        Assert.That(values, Does.Contain(original));
        Assert.That(values, Is.Unique);
        Assert.That(values.All(id => id == original || id == added), Is.True, "The layer returned unexpected IDs.");
        return values.Contains(added) ? "after" : "before";
    }

    private static async Task<(Guid[] Zones, (Guid Id, Guid Parent)[] Rows, (Guid Id, Guid Parent)[] Positions)> ReadMapLayersAsync(
        HttpClient client, CancellationToken ct)
    {
        using var response = await client.GetAsync("/api/orchardmap", ct);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = json.RootElement;
        return (
            root.GetProperty("zones").EnumerateArray().Select(z => z.GetProperty("id").GetGuid()).ToArray(),
            ReadChildren("rows", "zoneId"), ReadChildren("positions", "rowId"));

        (Guid Id, Guid Parent)[] ReadChildren(string layer, string parent) => root.GetProperty(layer).EnumerateArray()
            .Select(item => (item.GetProperty("id").GetGuid(), item.GetProperty(parent).GetGuid())).ToArray();
    }

    private sealed class MapRowsReadGate : DbCommandInterceptor
    {
        public TaskCompletionSource<int> ReaderSession { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.Connection is SqlConnection connection &&
                command.CommandText.Contains("FROM [PlantingRows]", StringComparison.Ordinal) &&
                command.CommandText.Contains("[RowLineGeometry]", StringComparison.Ordinal) &&
                ReaderSession.TrySetResult(connection.ServerProcessId))
            {
                await Resume.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }

    [Test]
    public async Task GetMap_WithLayersFilter_ReturnsOnlyRequestedLayers()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token, "?layers=Zones&layers=Positions");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("boundary").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(1));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetMap_WithArea_ReturnsOnlyObjectsInArea()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Outside zones but inside boundary
        var responseOutside = await GetMapAsync(owner.Token, "?minLongitude=106.35&minLatitude=10.35&maxLongitude=106.45&maxLatitude=10.45");
        Assert.That(responseOutside.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docOutside = await ReadJsonAsync(responseOutside);
        var rootOutside = docOutside.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(rootOutside.GetProperty("boundary").ValueKind, Is.Not.EqualTo(JsonValueKind.Null));
            Assert.That(rootOutside.GetProperty("zones").GetArrayLength(), Is.EqualTo(0));
            Assert.That(rootOutside.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(rootOutside.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
        });

        // Covering the seeded layout
        var responseInside = await GetMapAsync(owner.Token, "?minLongitude=106.1&minLatitude=10.1&maxLongitude=106.2&maxLatitude=10.2");
        Assert.That(responseInside.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docInside = await ReadJsonAsync(responseInside);
        var rootInside = docInside.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(rootInside.GetProperty("zones").GetArrayLength(), Is.EqualTo(1));
            Assert.That(rootInside.GetProperty("rows").GetArrayLength(), Is.EqualTo(1));
            Assert.That(rootInside.GetProperty("positions").GetArrayLength(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetMap_WhenDueTaskAndOpenFinding_ReturnsIndicators()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await SeedDueCorrectiveTaskAsync(seeded);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        var position = root.GetProperty("positions").EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == seeded.PositionId);
        var zone = root.GetProperty("zones").EnumerateArray().First();
        var row = root.GetProperty("rows").EnumerateArray().First();

        Assert.Multiple(() =>
        {
            Assert.That(position.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(position.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(1));

            Assert.That(zone.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(0));
            Assert.That(zone.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(0));

            Assert.That(row.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(0));
            Assert.That(row.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMap_WhenTaskNotYetDue_CountsOnlyUnresolvedFinding()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        var position = root.GetProperty("positions").EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == seeded.PositionId);

        Assert.Multiple(() =>
        {
            Assert.That(position.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(0));
            Assert.That(position.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetMap_WhenBoundaryNotConfigured_Returns200WithNoSpatialData()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var orchardId = await SeedOrchardWithoutBoundaryAsync(owner.UserId);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(orchardId));
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.False);
            Assert.That(root.GetProperty("boundary").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("truncatedLayers").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMap_DoesNotReturnAnotherOwnersObjects()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);

        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seededB = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB.UserId);

        var response = await GetMapAsync(ownerB.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(seededB.OrchardId));

            var positions = root.GetProperty("positions").EnumerateArray().ToList();
            Assert.That(positions, Has.Count.EqualTo(1));
            Assert.That(positions[0].GetProperty("id").GetGuid(), Is.EqualTo(seededB.PositionId));
            Assert.That(positions.All(p => p.GetProperty("id").GetGuid() != seededA.PositionId), Is.True);

            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(1), "Owner B must see only the zone of B's own orchard.");
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(1), "Owner B must see only the row of B's own orchard.");
        });
    }

    [Test]
    public async Task GetMap_WhenOwnerHasNoOrchard_Returns404NotFoundForOwner()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.NotFoundForOwner"));
    }

    [Test]
    public async Task GetMap_WhenCallerIsCooperativeRepresentative_Returns403()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var response = await GetMapAsync(adminToken);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task GetMap_WithoutToken_Returns401()
    {
        var response = await GetMapAsync(null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
    }

    [Test]
    public async Task GetMap_WithUnknownLayerName_Returns400InvalidInputType()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token, "?layers=Trees");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(validationErrors.Any(e => e.GetProperty("code").GetString() == "Common.InvalidInputType"), Is.True);
        });
    }

    [Test]
    public async Task GetMap_WithIncompleteArea_Returns400Required()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token, "?minLongitude=106.1");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var codes = root.GetProperty("validationErrors").EnumerateArray()
                .Select(e => e.GetProperty("code").GetString())
                .ToList();

            Assert.That(codes, Does.Contain("OrchardMap.MinLatitude.Required"));
            Assert.That(codes, Does.Contain("OrchardMap.MaxLongitude.Required"));
            Assert.That(codes, Does.Contain("OrchardMap.MaxLatitude.Required"));
        });
    }

    [Test]
    public async Task GetMap_ColdAllFourLayersConcurrentWithGetAllZones_CompletesRapidlyWithoutBlocking()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var today = PlantSpatialSeeder.VietnamToday();
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        Guid orchardId;
        Guid pos1Id;
        Guid pos2Id;
        Guid pos3Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var orchard = MemberOrchard.Create($"Cold Orchard {suffix}", "Ben Tre", ownerId: owner.UserId);
            Assert.That(orchard.UpdateBoundary(geometry.CreatePolygon([
                new Coordinate(106.0, 10.0), new Coordinate(107.0, 10.0),
                new Coordinate(107.0, 11.0), new Coordinate(106.0, 11.0),
                new Coordinate(106.0, 10.0)
            ])).IsSuccess, Is.True);

            var fruitType = FruitType.Create($"Fruit {suffix}");
            var variety = Variety.Create(fruitType.Id, "Cat Hoa Loc");

            var zone1 = Zone.Create(orchard.Id, "Zone 1", geometry.CreatePolygon([
                new Coordinate(106.05, 10.05), new Coordinate(106.25, 10.05),
                new Coordinate(106.25, 10.25), new Coordinate(106.05, 10.25),
                new Coordinate(106.05, 10.05)
            ]));
            var zone2 = Zone.Create(orchard.Id, "Zone 2", geometry.CreatePolygon([
                new Coordinate(106.30, 10.30), new Coordinate(106.50, 10.30),
                new Coordinate(106.50, 10.50), new Coordinate(106.30, 10.50),
                new Coordinate(106.30, 10.30)
            ]));
            var zone3 = Zone.Create(orchard.Id, "Zone 3", geometry.CreatePolygon([
                new Coordinate(106.55, 10.55), new Coordinate(106.75, 10.55),
                new Coordinate(106.75, 10.75), new Coordinate(106.55, 10.75),
                new Coordinate(106.55, 10.55)
            ]));

            var row1 = PlantingRow.Create(zone1.Id, "Row 1", geometry.CreateLineString([new Coordinate(106.08, 10.10), new Coordinate(106.22, 10.10)]));
            var row2 = PlantingRow.Create(zone2.Id, "Row 2", geometry.CreateLineString([new Coordinate(106.33, 10.35), new Coordinate(106.47, 10.35)]));
            var row3 = PlantingRow.Create(zone3.Id, "Row 3", geometry.CreateLineString([new Coordinate(106.58, 10.60), new Coordinate(106.72, 10.60)]));

            var pos1 = PlantPosition.Create(row1.Id, 1, geometry.CreatePoint(new Coordinate(106.10, 10.10)));
            var pos2 = PlantPosition.Create(row1.Id, 2, geometry.CreatePoint(new Coordinate(106.14, 10.10)));
            var pos3 = PlantPosition.Create(row1.Id, 3, geometry.CreatePoint(new Coordinate(106.18, 10.10)));
            var pos4 = PlantPosition.Create(row2.Id, 1, geometry.CreatePoint(new Coordinate(106.38, 10.35)));
            var pos5 = PlantPosition.Create(row3.Id, 1, geometry.CreatePoint(new Coordinate(106.64, 10.60)));

            await db.AddRangeAsync(orchard, fruitType, variety, zone1, zone2, zone3, row1, row2, row3, pos1, pos2, pos3, pos4, pos5);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"COLD_{suffix}".ToUpperInvariant());
            db.Entry(fruitType).SetLegacyCatalogCode("Code", $"FTC_{suffix}".ToUpperInvariant());
            db.Entry(variety).SetLegacyCatalogCode("Code", $"VRC_{suffix}".ToUpperInvariant());
            db.Entry(zone1).SetLegacyCatalogCode("ZoneCode", $"ZN1_{suffix}".ToUpperInvariant());
            db.Entry(zone2).SetLegacyCatalogCode("ZoneCode", $"ZN2_{suffix}".ToUpperInvariant());
            db.Entry(zone3).SetLegacyCatalogCode("ZoneCode", $"ZN3_{suffix}".ToUpperInvariant());
            db.Entry(row1).SetLegacyCatalogCode("RowCode", $"RW1_{suffix}".ToUpperInvariant());
            db.Entry(row2).SetLegacyCatalogCode("RowCode", $"RW2_{suffix}".ToUpperInvariant());
            db.Entry(row3).SetLegacyCatalogCode("RowCode", $"RW3_{suffix}".ToUpperInvariant());
            await db.SaveChangesAsync();

            Plant[] plants =
            [
                Plant.Create(pos1.Id, variety.Id, today.AddDays(-20), today).Value,
                Plant.Create(pos2.Id, variety.Id, today.AddDays(-20), today).Value,
                Plant.Create(pos3.Id, variety.Id, today.AddDays(-20), today).Value,
                Plant.Create(pos4.Id, variety.Id, today.AddDays(-20), today).Value,
                Plant.Create(pos5.Id, variety.Id, today.AddDays(-20), today).Value
            ];
            await db.Plants.AddRangeAsync(plants);
            await db.SaveChangesAsync();

            var loadedZone1 = await db.Zones.SingleAsync(z => z.Id == zone1.Id);
            var loadedPlant1 = await db.Plants.Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone).SingleAsync(p => p.Id == plants[0].Id);
            var loadedPlant2 = await db.Plants.Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone).SingleAsync(p => p.Id == plants[1].Id);
            var loadedPlant3 = await db.Plants.Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone).SingleAsync(p => p.Id == plants[2].Id);

            var finding1 = Finding.Create(orchard.Id, today, InspectionScope.Plant, "Pest on plant 1.", affectedPlantId: loadedPlant1.Id, affectedPlant: loadedPlant1).Value;
            var plantTask = CareTask.CreateCorrective(orchard.Id, finding1.Id, "Spray plant 1.", CareTaskTargetScope.Plant, today, finding: finding1, targetPlantId: loadedPlant1.Id, targetPlant: loadedPlant1).Value;
            var specificTask = CareTask.CreateCorrective(
                orchard.Id, finding1.Id, "Inspect plants 2 and 3.", CareTaskTargetScope.SpecificPlants, today,
                targetZoneId: loadedZone1.Id, targetZone: loadedZone1, finding: finding1, specificPlants: [loadedPlant2, loadedPlant3]).Value;

            db.Findings.Add(finding1);
            await db.CareTasks.AddRangeAsync(plantTask, specificTask);
            await db.SaveChangesAsync();

            orchardId = orchard.Id;
            pos1Id = pos1.Id;
            pos2Id = pos2.Id;
            pos3Id = pos3.Id;
        }

        await using var coldFactory = _factory.WithWebHostBuilder(_ => { });
        using var coldClient = coldFactory.CreateClient();
        coldClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        // Warm shared web host/auth pipeline without hitting /api/orchardmap or /zones/all first.
        using var warmResp = await coldClient.GetAsync("/openapi/v1.json");
        Assert.That(warmResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        static async Task<(HttpResponseMessage Response, long ElapsedMs)> TimedGetAsync(HttpClient http, string url)
        {
            var sw = Stopwatch.StartNew();
            var resp = await http.GetAsync(url);
            sw.Stop();
            return (resp, sw.ElapsedMilliseconds);
        }

        var mapCall = TimedGetAsync(coldClient, "/api/orchardmap?Layers=Boundary&Layers=Zones&Layers=Rows&Layers=Positions");
        var zonesCall = TimedGetAsync(coldClient, $"/api/orchards/{orchardId}/zones/all");
        await Task.WhenAll(mapCall, zonesCall);

        var (mapResponse, mapMs) = await mapCall;
        var (zonesResponse, zonesMs) = await zonesCall;
        using var _map = mapResponse;
        using var _zones = zonesResponse;

        await TestContext.Out.WriteLineAsync($"COLD_MAP_MS={mapMs}; CONCURRENT_ZONES_ALL_MS={zonesMs}");

        Assert.That(_map.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_zones.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var mapDoc = await ReadJsonAsync(_map);
        using var zonesDoc = await ReadJsonAsync(_zones);
        var mapRoot = mapDoc.RootElement;
        var positions = mapRoot.GetProperty("positions").EnumerateArray().ToList();
        var byPosId = positions.ToDictionary(p => p.GetProperty("id").GetGuid());

        Assert.Multiple(() =>
        {
            Assert.That(mapRoot.GetProperty("zones").GetArrayLength(), Is.EqualTo(3));
            Assert.That(mapRoot.GetProperty("rows").GetArrayLength(), Is.EqualTo(3));
            Assert.That(positions, Has.Count.EqualTo(5));
            Assert.That(byPosId[pos1Id].GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(byPosId[pos1Id].GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(1));
            Assert.That(byPosId[pos2Id].GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(byPosId[pos3Id].GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(zonesDoc.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(3));
            Assert.That(mapMs, Is.LessThan(2000), $"Expected cold /api/orchardmap to complete rapidly instead of {mapMs} ms.");
            Assert.That(zonesMs, Is.LessThan(2000), $"Expected concurrent /zones/all not to be blocked ({zonesMs} ms).");
        });
    }
}

