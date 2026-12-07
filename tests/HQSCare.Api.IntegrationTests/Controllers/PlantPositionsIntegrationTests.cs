using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Models;
#endif
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class PlantPositionsIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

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
        _client?.Dispose();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await _factory.DisposeAsync();
    }

    private static Polygon CreateNtsPolygon(double minX, double minY, double maxX, double maxY) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    private static LineString CreateNtsLineString(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private async Task<(HttpClient Client, MemberOrchard Orchard, Zone Zone, PlantingRow Row, Guid OwnerId)> SetupOwnerHierarchyAsync()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchard = MemberOrchard.Create(
            $"Vườn {suffix}",
            "Bến Tre",
            approximateArea: 5000m,
            contactInformation: "0901234567",
            ownerId: ownerId);

        orchard.UpdateBoundary(CreateNtsPolygon(105.70, 10.00, 105.80, 10.10));
        var zone = Zone.Create(orchard.Id, $"Khu {suffix}", CreateNtsPolygon(105.71, 10.01, 105.75, 10.05));
        var row = PlantingRow.Create(zone.Id, $"Hàng {suffix}", CreateNtsLineString(105.72, 10.02, 105.74, 10.04));
        await db.AddRangeAsync(orchard, zone, row);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"VO_{suffix}".ToUpperInvariant();
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN_{suffix}".ToUpperInvariant();
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"ROW_{suffix}".ToUpperInvariant();
#endif

        await db.SaveChangesAsync();

        return (client, orchard, zone, row, ownerId);
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("errorCode", out var code) ? code.GetString() : null;
    }

    [Test]
    public async Task PreviewPositions_GenerateMode_Returns200WithCandidatesAndSnapshotToken()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        var request = new PreviewPlantPositionsRequest("Generate", 3);
        var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Count, Is.EqualTo(3));
            Assert.That(result.Mode, Is.EqualTo("Generate"));
            Assert.That(result.Positions, Has.Count.EqualTo(3));
            Assert.That(result.Positions[0].PositionCode, Is.EqualTo(1));
            Assert.That(result.Positions[0].ExpectedAction, Is.EqualTo("Create"));
            Assert.That(result.LayoutSnapshotToken, Has.Length.EqualTo(43));
        });
    }

    [Test]
    public async Task ConfigurePositions_InitialGenerate_Returns200CreatesPositionsAndAudit()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Step 1: Preview
        var previewReq = new PreviewPlantPositionsRequest("Generate", 3);
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            previewReq);
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        Assert.That(preview, Is.Not.Null);

        // Step 2: Configure
        var configReq = new ConfigurePlantPositionsRequest("Generate", 3, preview!.LayoutSnapshotToken);
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            configReq);

        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var configResult = await configResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(configResult, Is.Not.Null);
            Assert.That(configResult!.Positions, Has.Count.EqualTo(3));
            Assert.That(configResult.Positions.All(p => p.ActionTaken == "Created"), Is.True);
        });

        // Step 3: Verify DB persistence and Audit
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbPositions = await db.PlantPositions.Where(p => p.PlantingRowId == row.Id).ToListAsync();
        Assert.That(dbPositions, Has.Count.EqualTo(3));

        var dbHistories = await db.ChangeHistories.Where(h => h.EntityType == "PlantPosition").ToListAsync();
        var rowHistory = dbHistories.Where(h => dbPositions.Any(p => p.Id == h.EntityId)).ToList();
        Assert.That(rowHistory, Has.Count.EqualTo(3));
        Assert.That(rowHistory.All(h => h.Action == "Create"), Is.True);
    }

    [Test]
    public async Task ConfigurePositions_ExactEquality_Returns200UnchangedWithoutAudit()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Initial generation of 3 positions
        var preview1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 3))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var resp1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 3, preview1!.LayoutSnapshotToken));
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        int historiesCountBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            historiesCountBefore = await db.ChangeHistories.CountAsync(h => h.EntityType == "PlantPosition");
        }

        // Preview again with exact same parameters
        var preview2 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 3))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        // Configure with same parameters -> No-op (200 OK)
        var configResp2 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 3, preview2!.LayoutSnapshotToken));

        Assert.That(configResp2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var configResult2 = await configResp2.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(configResult2, Is.Not.Null);
            Assert.That(configResult2!.Positions.All(p => p.ActionTaken == "Unchanged"), Is.True);
        });

        // Verify no new ChangeHistory records created
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var historiesCountAfter = await db.ChangeHistories.CountAsync(h => h.EntityType == "PlantPosition");
            Assert.That(historiesCountAfter, Is.EqualTo(historiesCountBefore));
        }
    }

    [Test]
    public async Task ConfigurePositions_StaleToken_Returns409LayoutStale()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        var fakeToken = new string('Z', 43);
        var configReq = new ConfigurePlantPositionsRequest("Generate", 3, fakeToken);
        var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            configReq);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(response);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.LayoutStale.Code));
    }

    [Test]
    public async Task ConfigurePositions_AppendMode_AppendsPositionsWithSequentialCodes()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Initial generate of 1 position (placed at 0.5 * length)
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 1))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 1, p1!.LayoutSnapshotToken));
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // 2. Append 2 positions on (0.5 * length, length]
        var pAppendResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Append", 2));
        Assert.That(pAppendResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pAppend = await pAppendResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var configAppendResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Append", 2, pAppend!.LayoutSnapshotToken));

        var errorBody = await configAppendResp.Content.ReadAsStringAsync();
        Assert.That(configAppendResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), errorBody);
        var configAppend = await configAppendResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(configAppend, Is.Not.Null);
            Assert.That(configAppend!.Positions, Has.Count.EqualTo(3));
            Assert.That(configAppend.Positions[0].PositionCode, Is.EqualTo(1));
            Assert.That(configAppend.Positions[1].PositionCode, Is.EqualTo(2));
            Assert.That(configAppend.Positions[2].PositionCode, Is.EqualTo(3));
            Assert.That(configAppend.Positions[0].ActionTaken, Is.EqualTo("Unchanged"));
            Assert.That(configAppend.Positions[1].ActionTaken, Is.EqualTo("Created"));
            Assert.That(configAppend.Positions[2].ActionTaken, Is.EqualTo("Created"));
        });
    }

    [Test]
    public async Task ConfigurePositions_AppendWhenRowLengthExhausted_Returns409RowLengthExhausted()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Initial generate of 2 positions -> position 2 is at end of line (s = length)
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, p1!.LayoutSnapshotToken));
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // 2. Append when remaining length is exhausted -> 409 Conflict
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Append", 1));

        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(previewResp);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.RowLengthExhausted.Code));
    }

    [Test]
    public async Task CorrectPositionCoordinates_ValidCorrection_UpdatesCoordinatesAndRecordsAudit()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Initial generate of 2 positions so the row has multiple child positions
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, p1!.LayoutSnapshotToken));

        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var configResult = await configResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        var position = configResult!.Positions[0];

        // Update row geometry to 205 vertices in DB to verify PATCH does not apply Row vertex guard or hydrate Row geometry/children
        using (var prepScope = _factory.Services.CreateScope())
        {
            var prepDb = prepScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var lineCoords = new Coordinate[205];
            for (int i = 0; i < 205; i++)
            {
                lineCoords[i] = new Coordinate(105.72 + (i * 0.00008), 10.02 + (i * 0.00008));
            }
            var dbRow = await prepDb.PlantingRows.FindAsync(row.Id);
            dbRow!.UpdateGeometry(GeometryFactory.CreateLineString(lineCoords));
            await prepDb.SaveChangesAsync();
        }

        var rowGetByIdCalls = 0;
        var rowExistsInZoneCalls = 0;
        var posGetByIdCalls = 0;
        var posGetByRowIdCalls = 0;

        using var observedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var rowDesc = services.Single(d => d.ServiceType == typeof(IPlantingRowRepository));
                services.Remove(rowDesc);
                services.AddScoped<IPlantingRowRepository>(sp =>
                    new ObservingPlantingRowRepository(
                        new PlantingRowRepository(sp.GetRequiredService<ApplicationDbContext>()),
                        () => Interlocked.Increment(ref rowGetByIdCalls),
                        () => Interlocked.Increment(ref rowExistsInZoneCalls)));

                var posDesc = services.Single(d => d.ServiceType == typeof(IPlantPositionRepository));
                services.Remove(posDesc);
                services.AddScoped<IPlantPositionRepository>(sp =>
                    new ObservingPlantPositionRepository(
                        new PlantPositionRepository(sp.GetRequiredService<ApplicationDbContext>()),
                        () => Interlocked.Increment(ref posGetByIdCalls),
                        () => Interlocked.Increment(ref posGetByRowIdCalls)));
            });
        });

        using var observedClient = observedFactory.CreateClient();
        observedClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        // 2. Correct coordinates inside zone [105.71, 10.01] to [105.75, 10.05]
        var newCoords = new PositionCoordinatesDto(105.725, 10.025);
        var patchReq = new CorrectPlantPositionCoordinatesRequest(newCoords, position.RowVersion);

        var patchResp = await observedClient.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{position.Id}",
            patchReq);

        Assert.That(patchResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var patchResult = await patchResp.Content.ReadFromJsonAsync<PlantPositionResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(patchResult, Is.Not.Null);
            Assert.That(patchResult!.Coordinates.Longitude, Is.EqualTo(105.725));
            Assert.That(patchResult.Coordinates.Latitude, Is.EqualTo(10.025));
            Assert.That(rowExistsInZoneCalls, Is.EqualTo(1));
            Assert.That(rowGetByIdCalls, Is.EqualTo(0));
            Assert.That(posGetByIdCalls, Is.EqualTo(1));
            Assert.That(posGetByRowIdCalls, Is.EqualTo(0));
        });

        // Verify audit history recorded
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var updateHistory = await db.ChangeHistories
            .Where(h => h.EntityId == position.Id && h.Action == "Update")
            .FirstOrDefaultAsync();
        Assert.That(updateHistory, Is.Not.Null);
        Assert.That(updateHistory!.ChangedFields, Is.EqualTo("Coordinates"));
    }

    [Test]
    public async Task CorrectPositionCoordinates_StaleRowVersion_Returns409ConcurrencyConflict()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 1))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 1, p1!.LayoutSnapshotToken));

        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var configResult = await configResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        var position = configResult!.Positions.Single();

        var staleRowVersion = Convert.ToBase64String(new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 });
        var patchReq = new CorrectPlantPositionCoordinatesRequest(
            new PositionCoordinatesDto(105.725, 10.025), staleRowVersion);

        var patchResp = await client.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{position.Id}",
            patchReq);

        Assert.That(patchResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(patchResp);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task GetPositions_Returns200WithPositionsList()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Generate 2 positions
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, p1!.LayoutSnapshotToken));
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // GET positions
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var list = await response.Content.ReadFromJsonAsync<PlantPositionListResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(list, Is.Not.Null);
            Assert.That(list!.RowCount, Is.EqualTo(2));
            Assert.That(list.Positions, Has.Count.EqualTo(2));
            Assert.That(list.Positions[0].PositionCode, Is.EqualTo(1));
            Assert.That(list.Positions[1].PositionCode, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task AccessControl_NonOwner_Returns404NotFound()
    {
        var (_, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Create a different user (also an orchard owner, but owns a different orchard)
        var (otherToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var otherClient = _factory.CreateClient();
        otherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);

        var response = await otherClient.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task ConfigurePositions_GenerateLessThanExisting_ReducesTailPositions()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Initial generate of 3 positions
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 3))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 3, p1!.LayoutSnapshotToken));
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // 2. Preview Generate 2 (N=2 < M=3) -> 200 OK with 1 surplus position
        var pReduceResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(pReduceResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pReduce = await pReduceResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        Assert.That(pReduce!.SurplusCount, Is.EqualTo(1));

        // 3. Configure Generate 2 with valid token -> 201 Created and remaining count is 2
        var rReduceResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, pReduce.LayoutSnapshotToken));
        Assert.That(rReduceResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var rReduce = await rReduceResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        Assert.That(rReduce!.TotalPositions, Is.EqualTo(2));
    }

    [Test]
    public async Task EndedPlant_ConsistencyAcrossAllEndpoints_HasPlantIsTrueAndDoesNotBlockGenerate()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Generate 1 position
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 1))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 1, p1!.LayoutSnapshotToken));
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var configResult = await r1.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        var positionId = configResult!.Positions.Single().Id;

        // 2. Seed an Ended Plant linked to this position in the database
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var fruitType = FruitType.Create($"Grapefruit {positionId:N}");
            var variety = Variety.Create(fruitType.Id, "Ruby Grapefruit");
            await db.AddRangeAsync(fruitType, variety);
#if !NAME_KEY_DROP
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

            var endedPlant = Plant.CreateHistorical(
                positionId,
                variety.Id,
                new DateOnly(2025, 1, 1),
                PlantLifecycleStatus.Ended,
                new DateOnly(2025, 6, 1),
                new DateOnly(2026, 1, 1),
                "Historical ended tree").Value;
            db.Plants.Add(endedPlant);
            await db.SaveChangesAsync();
        }

        // 3. GET positions -> hasPlant is true
        var getResp = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var getList = await getResp.Content.ReadFromJsonAsync<PlantPositionListResponse>(JsonOptions);
        Assert.That(getList!.Positions.Single().HasPlant, Is.True);

        // 4. Preview Append -> existing position preserved with Action Unchanged
        var prevAppendResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Append", 1));
        Assert.That(prevAppendResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var prevAppend = await prevAppendResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        Assert.That(prevAppend!.Positions[0].ExistingPositionId, Is.EqualTo(positionId));

        // 5. Configure Append -> existing position in response has hasPlant = true
        var configAppendResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Append", 1, prevAppend.LayoutSnapshotToken));
        Assert.That(configAppendResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var configAppend = await configAppendResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        Assert.That(configAppend!.Positions[0].HasPlant, Is.True);

        // 6. PATCH position coordinates -> response has hasPlant = true
        var existingPos = configAppend.Positions[0];
        var patchResp = await client.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{existingPos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.725, 10.025), existingPos.RowVersion));
        Assert.That(patchResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var patchResult = await patchResp.Content.ReadFromJsonAsync<PlantPositionResponse>(JsonOptions);
        Assert.That(patchResult!.HasPlant, Is.True);

        // 7. Preview Generate (with only historical Ended plant) -> 200 OK (only Active plants block regeneration)
        var prevGenResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(prevGenResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ProjectionTie_InIntegration_BreaksToMaximumMeasure()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Setup U-shaped line (0,0) -> (10,0) -> (10,10) -> (0,10) of length 30
        // and zone covering (-5,-5) to (15,15)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbOrchard = await db.MemberOrchards.FindAsync(orchard.Id);
            dbOrchard!.UpdateBoundary(CreateNtsPolygon(-10, -10, 20, 20));

            var dbZone = await db.Zones.FindAsync(zone.Id);
            dbZone!.UpdatePolygon(CreateNtsPolygon(-5, -5, 15, 15));

            var dbRow = await db.PlantingRows.FindAsync(row.Id);
            dbRow!.UpdateGeometry(GeometryFactory.CreateLineString([
                new Coordinate(0, 0),
                new Coordinate(10, 0),
                new Coordinate(10, 10),
                new Coordinate(0, 10)
            ]));

            // Place initial position at (5, 5), equidistant to segment 0 (measure 5) and segment 2 (measure 25)
            var pos = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(5, 5)));
            db.PlantPositions.Add(pos);

            await db.SaveChangesAsync();
        }

        // Preview Append 1 -> Tie-break must pick maximum measure (25.0), continuation ends at (0, 10) measure 30.0
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Append", 1));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(preview, Is.Not.Null);
            Assert.That(preview!.Positions, Has.Count.EqualTo(2));
            var appended = preview.Positions[1];
            Assert.That(appended.ExpectedAction, Is.EqualTo("Create"));
            Assert.That(appended.Coordinates.Longitude, Is.EqualTo(0.0).Within(1e-6));
            Assert.That(appended.Coordinates.Latitude, Is.EqualTo(10.0).Within(1e-6));
            Assert.That(appended.MeasureAlongRow, Is.EqualTo(30.0).Within(1e-6));
        });

        // Configure Append 1 -> Creates position at (0, 10)
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Append", 1, preview!.LayoutSnapshotToken));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var config = await configResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        Assert.That(config!.Positions[1].Coordinates.Longitude, Is.EqualTo(0.0).Within(1e-6));
        Assert.That(config.Positions[1].Coordinates.Latitude, Is.EqualTo(10.0).Within(1e-6));
    }

    [Test]
    public async Task Boundaries_WhenCountExceeds500_Returns400ValidationError()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Count = 501 on Preview
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 501));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Count = 501 on Configure
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 501, new string('A', 43)));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Boundaries_WhenRowTotalCapacityExceeds2000_Returns409ResourceBudgetExceeded()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Seed 1999 positions directly into DB
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var positions = new List<PlantPosition>();
            for (int i = 1; i <= 1999; i++)
            {
                positions.Add(PlantPosition.Create(row.Id, i, GeometryFactory.CreatePoint(new Coordinate(105.72 + (i * 0.00001), 10.02 + (i * 0.00001)))));
            }
            db.PlantPositions.AddRange(positions);
            await db.SaveChangesAsync();
        }

        // Preview Append 2: 1999 + 2 = 2001 > 2000 -> 409 ResourceBudgetExceeded
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Append", 2));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(previewResp);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));

        // Configure Append 2 -> 409 ResourceBudgetExceeded
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Append", 2, new string('A', 43)));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var configErrorCode = await ReadErrorCodeAsync(configResp);
        Assert.That(configErrorCode, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));
    }

    [Test]
    public async Task Boundaries_WhenZoneVerticesExceed500_Returns409ResourceBudgetExceeded()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Create a regular polygon with 505 vertices (504 segments + closing point)
        var center = new Coordinate(105.73, 10.03);
        var radius = 0.03;
        var coords = new Coordinate[505];
        for (int i = 0; i < 504; i++)
        {
            var angle = 2.0 * Math.PI * i / 504;
            coords[i] = new Coordinate(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
        }
        coords[504] = new Coordinate(coords[0].X, coords[0].Y);
        var bigPolygon = GeometryFactory.CreatePolygon(coords);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbOrchard = await db.MemberOrchards.FindAsync(orchard.Id);
            dbOrchard!.UpdateBoundary(CreateNtsPolygon(105.6, 9.9, 105.9, 10.2));

            var dbZone = await db.Zones.FindAsync(zone.Id);
            dbZone!.UpdatePolygon(bigPolygon);

            // Add 1 position for PATCH testing
            var pos = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03)));
            db.PlantPositions.Add(pos);

            await db.SaveChangesAsync();
        }

        // Preview -> 409 ResourceBudgetExceeded
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var pCode = await ReadErrorCodeAsync(previewResp);
        Assert.That(pCode, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));

        // Configure -> 409 ResourceBudgetExceeded
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var cCode = await ReadErrorCodeAsync(configResp);
        Assert.That(cCode, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));

        // PATCH position coordinates -> 409 ResourceBudgetExceeded
        Guid existingPosId;
        byte[] rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pos = await db.PlantPositions.FirstAsync(p => p.PlantingRowId == row.Id);
            existingPosId = pos.Id;
            rowVersion = pos.RowVersion;
        }

        var patchResp = await client.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{existingPosId}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.731, 10.031), Convert.ToBase64String(rowVersion)));
        Assert.That(patchResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var patchCode = await ReadErrorCodeAsync(patchResp);
        Assert.That(patchCode, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));
    }

    [Test]
    public async Task Boundaries_WhenRowVerticesExceed200_Returns409ResourceBudgetExceeded()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Create line string with 205 vertices
        var lineCoords = new Coordinate[205];
        for (int i = 0; i < 205; i++)
        {
            lineCoords[i] = new Coordinate(105.72 + i * 0.00008, 10.02 + i * 0.00008);
        }
        var bigLine = GeometryFactory.CreateLineString(lineCoords);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbRow = await db.PlantingRows.FindAsync(row.Id);
            dbRow!.UpdateGeometry(bigLine);
            await db.SaveChangesAsync();
        }

        // Preview -> 409 ResourceBudgetExceeded
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var pCode = await ReadErrorCodeAsync(previewResp);
        Assert.That(pCode, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));

        // Configure -> 409 ResourceBudgetExceeded
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var cCode = await ReadErrorCodeAsync(configResp);
        Assert.That(cCode, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));
    }

    [Test]
    public async Task Interleaving_WhenRowGeometryChangesBeforeConfigure_Returns409LayoutStale()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Preview Generate 2 -> receives Token T1
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        // 2. Another transaction updates row line geometry (bumping PlantingRow.RowVersion)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbRow = await db.PlantingRows.FindAsync(row.Id);
            dbRow!.UpdateGeometry(GeometryFactory.CreateLineString([
                new Coordinate(105.721, 10.021),
                new Coordinate(105.739, 10.039)
            ]));
            await db.SaveChangesAsync();
        }

        // 3. Configure using Token T1 -> 409 LayoutStale
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, preview!.LayoutSnapshotToken));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(configResp);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.LayoutStale.Code));
    }

    [Test]
    public async Task Interleaving_WhenPhantomPositionInsertedBeforeConfigure_Returns409LayoutStale()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Generate 1 position
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 1))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 1, p1!.LayoutSnapshotToken));

        // 2. Preview Append 1 -> receives Token T1
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Append", 1));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        // 3. Phantom insert: another transaction inserts position 2 directly in DB
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var phantom = PlantPosition.Create(row.Id, 2, GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03)));
            db.PlantPositions.Add(phantom);
            await db.SaveChangesAsync();
        }

        // 4. Configure using Token T1 -> 409 LayoutStale
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Append", 1, preview!.LayoutSnapshotToken));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(configResp);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.LayoutStale.Code));
    }

    [Test]
    public async Task Interleaving_WhenPositionCoordinatesCorrectedBeforeConfigure_Returns409LayoutStale()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // 1. Generate 1 position
        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 1))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 1, p1!.LayoutSnapshotToken));
        var c1 = await r1.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        var pos = c1!.Positions.Single();

        // 2. Preview Append 1 -> Token T1 captures current position coordinates
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Append", 1));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);

        // 3. Correct position coordinates via PATCH
        var patchResp = await client.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.725, 10.025), pos.RowVersion));
        Assert.That(patchResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 4. Configure Append 1 using Token T1 -> 409 LayoutStale (coordinates changed)
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Append", 1, preview!.LayoutSnapshotToken));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(configResp);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.LayoutStale.Code));
    }

    [Test]
    public async Task Interleaving_ConcurrentPatchWithStaleRowVersion_Returns409ConcurrencyConflict()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        var p1 = await (await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 1))).Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 1, p1!.LayoutSnapshotToken));
        var c1 = await r1.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(JsonOptions);
        var pos = c1!.Positions.Single();

        // First PATCH: succeeds and increments RowVersion
        var patch1 = await client.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.725, 10.025), pos.RowVersion));
        Assert.That(patch1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Second concurrent PATCH using the old RowVersion -> 409 ConcurrencyConflict
        var patch2 = await client.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.728, 10.028), pos.RowVersion));
        Assert.That(patch2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var errorCode = await ReadErrorCodeAsync(patch2);
        Assert.That(errorCode, Is.EqualTo(PlantPositionErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task HierarchyMasking_ForeignZoneOrRow_Returns404NotFoundWithoutDisclosingBudgetOrPlants()
    {
        var (clientA, orchardA, zoneA, rowA, _) = await SetupOwnerHierarchyAsync();
        var (_, orchardB, zoneB, rowB, _) = await SetupOwnerHierarchyAsync();

        // Setup foreign Zone B with > 500 vertices (would exceed budget if evaluated)
        // Setup foreign Row B with a Plant in DB (would violate CannotRegenerateWithPlants if evaluated)
        Guid posBId;
        string posBRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var posB = PlantPosition.Create(rowB.Id, 1, GeometryFactory.CreatePoint(new Coordinate(105.725, 10.02)));
            db.PlantPositions.Add(posB);
            await db.SaveChangesAsync();
            posBId = posB.Id;
            posBRowVersion = Convert.ToBase64String(posB.RowVersion);

            var fruitType = FruitType.Create($"SRM {posBId:N}", "Sau rieng");
            var variety = Variety.Create(fruitType.Id, "R6M");
            await db.AddRangeAsync(fruitType, variety);
#if !NAME_KEY_DROP
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("Sau Rieng Mask");
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("Ri6 Mask");
#endif
            await db.SaveChangesAsync();

            var plant = Plant.Create(
                posB.Id,
                variety.Id,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 11, 5));
            db.Plants.Add(plant.Value);

            var coords = new Coordinate[505];
            double cx = 105.75, cy = 10.05, r = 0.01;
            for (int i = 0; i < 504; i++)
            {
                double angle = 2 * Math.PI * i / 504;
                coords[i] = new Coordinate(cx + (r * Math.Cos(angle)), cy + (r * Math.Sin(angle)));
            }
            coords[504] = coords[0];
            var complexPoly = GeometryFactory.CreatePolygon(coords);
            var overBudgetZone = Zone.Create(orchardB.Id, "Over Budget Zone", complexPoly);
            db.Zones.Add(overBudgetZone);
#if !NAME_KEY_DROP
            db.Entry(overBudgetZone).Property<string>("ZoneCode").CurrentValue = "ZN_OVER";
#endif
            await db.SaveChangesAsync();
        }

        // 1. Owner A queries with Orchard A and Zone B (foreign zone belonging to Orchard B) -> 404 Zone.NotFound
        var previewForeignZoneResp = await clientA.PostAsJsonAsync(
            $"/api/orchards/{orchardA.Id}/zones/{zoneB.Id}/rows/{rowA.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(previewForeignZoneResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var pZoneCode = await ReadErrorCodeAsync(previewForeignZoneResp);
        Assert.That(pZoneCode, Is.EqualTo(ZoneErrors.NotFound(zoneB.Id).Code));

        // 2. Owner A configures with Orchard A and Zone B -> 404 Zone.NotFound
        var configForeignZoneResp = await clientA.PostAsJsonAsync(
            $"/api/orchards/{orchardA.Id}/zones/{zoneB.Id}/rows/{rowA.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        Assert.That(configForeignZoneResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var cZoneCode = await ReadErrorCodeAsync(configForeignZoneResp);
        Assert.That(cZoneCode, Is.EqualTo(ZoneErrors.NotFound(zoneB.Id).Code));

        // 3. Owner A queries with Orchard A, Zone A, and Row B (foreign row belonging to Zone B, with plants)
        // Must return 404 PlantingRow.NotFound, NOT 409 CannotRegenerateWithPlants!
        var previewForeignRowResp = await clientA.PostAsJsonAsync(
            $"/api/orchards/{orchardA.Id}/zones/{zoneA.Id}/rows/{rowB.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(previewForeignRowResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var pRowCode = await ReadErrorCodeAsync(previewForeignRowResp);
        Assert.That(pRowCode, Is.EqualTo(PlantingRowErrors.NotFound(rowB.Id).Code));

        // 4. Owner A configures with Orchard A, Zone A, and Row B
        // Must return 404 PlantingRow.NotFound, NOT 409 CannotRegenerateWithPlants!
        var configForeignRowResp = await clientA.PostAsJsonAsync(
            $"/api/orchards/{orchardA.Id}/zones/{zoneA.Id}/rows/{rowB.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        Assert.That(configForeignRowResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var cRowCode = await ReadErrorCodeAsync(configForeignRowResp);
        Assert.That(cRowCode, Is.EqualTo(PlantingRowErrors.NotFound(rowB.Id).Code));

        // 5. Owner A sends PATCH with Orchard A, Zone A, and foreign Row B
        // Must return 404 PlantingRow.NotFound via scalar ExistsInZoneAsync without hydrating RowB or loading Position!
        var patchRowGetByIdCalls = 0;
        var patchRowExistsInZoneCalls = 0;
        var patchPosGetByIdCalls = 0;
        var patchPosGetByRowIdCalls = 0;

        using (var patchObservedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var rowDesc = services.Single(d => d.ServiceType == typeof(IPlantingRowRepository));
                services.Remove(rowDesc);
                services.AddScoped<IPlantingRowRepository>(sp =>
                    new ObservingPlantingRowRepository(
                        new PlantingRowRepository(sp.GetRequiredService<ApplicationDbContext>()),
                        () => Interlocked.Increment(ref patchRowGetByIdCalls),
                        () => Interlocked.Increment(ref patchRowExistsInZoneCalls)));

                var posDesc = services.Single(d => d.ServiceType == typeof(IPlantPositionRepository));
                services.Remove(posDesc);
                services.AddScoped<IPlantPositionRepository>(sp =>
                    new ObservingPlantPositionRepository(
                        new PlantPositionRepository(sp.GetRequiredService<ApplicationDbContext>()),
                        () => Interlocked.Increment(ref patchPosGetByIdCalls),
                        () => Interlocked.Increment(ref patchPosGetByRowIdCalls)));
            });
        }))
        {
            using var patchClientA = patchObservedFactory.CreateClient();
            patchClientA.DefaultRequestHeaders.Authorization = clientA.DefaultRequestHeaders.Authorization;

            var patchForeignRowResp = await patchClientA.PatchAsJsonAsync(
                $"/api/orchards/{orchardA.Id}/zones/{zoneA.Id}/rows/{rowB.Id}/positions/{posBId}",
                new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.725, 10.025), posBRowVersion));

            Assert.That(patchForeignRowResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            var patchRowCode = await ReadErrorCodeAsync(patchForeignRowResp);
            Assert.Multiple(() =>
            {
                Assert.That(patchRowCode, Is.EqualTo(PlantingRowErrors.NotFound(rowB.Id).Code));
                Assert.That(patchRowExistsInZoneCalls, Is.EqualTo(1));
                Assert.That(patchRowGetByIdCalls, Is.EqualTo(0));
                Assert.That(patchPosGetByIdCalls, Is.EqualTo(0));
                Assert.That(patchPosGetByRowIdCalls, Is.EqualTo(0));
            });
        }

        // 6. Verify no mutations or audits in DB
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var posCountA = await db.PlantPositions.CountAsync(p => p.PlantingRowId == rowA.Id);
            Assert.That(posCountA, Is.EqualTo(0));
            var auditsA = await db.ChangeHistories.Where(h => h.EntityType == "PlantPosition" && h.ChangedBy == orchardA.OwnerId).ToListAsync();
            Assert.That(auditsA, Is.Empty);
        }
    }

    private sealed class InstrumentedSpatialTransactionManager(
        ISpatialTransactionManager inner,
        Action<bool> onScopeAcquired,
        Action onRollback,
        SemaphoreSlim rollbackCompletedSemaphore) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            onScopeAcquired(scope.IsAcquired);
            return new InstrumentedScope(scope, onRollback, rollbackCompletedSemaphore);
        }

        private sealed class InstrumentedScope(
            ISpatialTransactionScope innerScope,
            Action onRollback,
            SemaphoreSlim rollbackCompletedSemaphore) : ISpatialTransactionScope
        {
            public bool IsAcquired => innerScope.IsAcquired;

            public Task CommitAsync(CancellationToken ct = default) => innerScope.CommitAsync(ct);

            public async Task RollbackAsync(CancellationToken ct = default)
            {
                try
                {
                    await innerScope.RollbackAsync(ct);
                    onRollback();
                }
                finally
                {
                    if (rollbackCompletedSemaphore.CurrentCount == 0)
                    {
                        try { rollbackCompletedSemaphore.Release(); } catch (SemaphoreFullException) { }
                    }
                }
            }

            public ValueTask DisposeAsync() => innerScope.DisposeAsync();
        }
    }

    private sealed class CoordinatingPlantPositionRepository(
        IPlantPositionRepository inner,
        Func<CancellationToken, Task> onBeforeAddRange)
        : IPlantPositionRepository
    {
        public Task<PlantPosition?> GetByIdAsync(Guid id, CancellationToken ct = default) => inner.GetByIdAsync(id, ct);
        public Task<IReadOnlyList<PlantPosition>> GetByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.GetByRowIdAsync(rowId, ct);
        public Task<int> GetCountByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.GetCountByRowIdAsync(rowId, ct);
        public Task<int> GetMaxPositionCodeByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.GetMaxPositionCodeByRowIdAsync(rowId, ct);
        public Task<bool> HasSoftDeletedByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.HasSoftDeletedByRowIdAsync(rowId, ct);
        public Task AddAsync(PlantPosition plantPosition, CancellationToken ct = default) => inner.AddAsync(plantPosition, ct);

        public async Task AddRangeAsync(IEnumerable<PlantPosition> plantPositions, CancellationToken ct = default)
        {
            await onBeforeAddRange(ct);
            await inner.AddRangeAsync(plantPositions, ct);
        }

        public void Remove(PlantPosition plantPosition) => inner.Remove(plantPosition);
        public void RemoveRange(IEnumerable<PlantPosition> plantPositions) => inner.RemoveRange(plantPositions);
        public void SetOriginalRowVersion(PlantPosition plantPosition, byte[] rowVersion) => inner.SetOriginalRowVersion(plantPosition, rowVersion);
    }

    private sealed class ObservingPlantingRowRepository(
        IPlantingRowRepository inner,
        Action onGetById,
        Action onExistsInZone)
        : IPlantingRowRepository
    {
#if NAME_KEY_DROP
        public Task AddAsync(PlantingRow plantingRow, CancellationToken ct) => inner.AddAsync(plantingRow, ct);
#endif

        public Task<PlantingRow?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            onGetById();
            return inner.GetByIdAsync(id, ct);
        }

        public Task<bool> ExistsInZoneAsync(Guid plantingRowId, Guid zoneId, CancellationToken ct = default)
        {
            onExistsInZone();
            return inner.ExistsInZoneAsync(plantingRowId, zoneId, ct);
        }

        public Task<int?> GetVertexCountByIdAsync(Guid plantingRowId, Guid? zoneId = null, CancellationToken ct = default) =>
            inner.GetVertexCountByIdAsync(plantingRowId, zoneId, ct);

        public Task<IReadOnlyList<PlantingRow>> GetByZoneIdAsync(Guid zoneId, CancellationToken ct = default) =>
            inner.GetByZoneIdAsync(zoneId, ct);

        public Task<bool> HasAssociatedHistoryAsync(Guid plantingRowId, CancellationToken ct = default) =>
            inner.HasAssociatedHistoryAsync(plantingRowId, ct);

        public void Remove(PlantingRow plantingRow) =>
            inner.Remove(plantingRow);

        public void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion) =>
            inner.SetOriginalRowVersion(plantingRow, rowVersion);
    }

    private sealed class ObservingPlantPositionRepository(
        IPlantPositionRepository inner,
        Action onGetById,
        Action onGetByRowId)
        : IPlantPositionRepository
    {
        public Task<PlantPosition?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            onGetById();
            return inner.GetByIdAsync(id, ct);
        }

        public Task<IReadOnlyList<PlantPosition>> GetByRowIdAsync(Guid rowId, CancellationToken ct = default)
        {
            onGetByRowId();
            return inner.GetByRowIdAsync(rowId, ct);
        }

        public Task<int> GetCountByRowIdAsync(Guid rowId, CancellationToken ct = default) =>
            inner.GetCountByRowIdAsync(rowId, ct);

        public Task<int> GetMaxPositionCodeByRowIdAsync(Guid rowId, CancellationToken ct = default) =>
            inner.GetMaxPositionCodeByRowIdAsync(rowId, ct);

        public Task<bool> HasSoftDeletedByRowIdAsync(Guid rowId, CancellationToken ct = default) =>
            inner.HasSoftDeletedByRowIdAsync(rowId, ct);

        public Task AddAsync(PlantPosition plantPosition, CancellationToken ct = default) =>
            inner.AddAsync(plantPosition, ct);

        public Task AddRangeAsync(IEnumerable<PlantPosition> plantPositions, CancellationToken ct = default) =>
            inner.AddRangeAsync(plantPositions, ct);

        public void Remove(PlantPosition plantPosition) =>
            inner.Remove(plantPosition);

        public void RemoveRange(IEnumerable<PlantPosition> plantPositions) =>
            inner.RemoveRange(plantPositions);

        public void SetOriginalRowVersion(PlantPosition plantPosition, byte[] rowVersion) =>
            inner.SetOriginalRowVersion(plantPosition, rowVersion);
    }

    private sealed class TestReadCoordinationInterceptor(string triggerKeyword) : DbCommandInterceptor, IDisposable
    {
        private readonly SemaphoreSlim _readerExecuted = new(0, 1);
        private readonly SemaphoreSlim _releaseReader = new(0, 1);
        private int _interceptedCount;

        public Task WaitForReaderExecutedAsync(CancellationToken ct = default) => _readerExecuted.WaitAsync(ct);

        public void ReleaseReader()
        {
            if (_releaseReader.CurrentCount == 0)
            {
                try { _releaseReader.Release(); } catch (SemaphoreFullException) { }
            }
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(triggerKeyword) &&
                command.CommandText.Contains("SELECT") &&
                Interlocked.Increment(ref _interceptedCount) == 1)
            {
                _readerExecuted.Release();
                await _releaseReader.WaitAsync(cancellationToken);
            }

            return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public void Dispose()
        {
            _readerExecuted.Dispose();
            _releaseReader.Dispose();
        }
    }

    [Test]
    public async Task InFlightCancellation_WhenRequestCancelled_AbortsOperationAndRollsBack()
    {
        var (client, orchard, zone, row, ownerId) = await SetupOwnerHierarchyAsync();

        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 10));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(JsonOptions);
        Assert.That(preview, Is.Not.Null);

        var scopeAcquired = false;
        var rollbackObserved = false;
        using var cts = new CancellationTokenSource();
        using var addRangeInvokedSemaphore = new SemaphoreSlim(0, 1);
        using var rollbackCompletedSemaphore = new SemaphoreSlim(0, 1);

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var txDescriptor = services.Single(d => d.ServiceType == typeof(ISpatialTransactionManager));
                services.Remove(txDescriptor);
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new SpatialTransactionManager(db);
                    return new InstrumentedSpatialTransactionManager(
                        inner,
                        acquired => scopeAcquired = acquired,
                        () => rollbackObserved = true,
                        rollbackCompletedSemaphore);
                });

                var descriptor = services.Single(d => d.ServiceType == typeof(IPlantPositionRepository));
                services.Remove(descriptor);
                services.AddScoped<IPlantPositionRepository>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new PlantPositionRepository(db);
                    return new CoordinatingPlantPositionRepository(inner, async ct =>
                    {
                        addRangeInvokedSemaphore.Release();
                        await cts.CancelAsync();
                        ct.ThrowIfCancellationRequested();
                    });
                });
            });
        });

        using var coordinatedClient = customFactory.CreateClient();
        coordinatedClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        var requestMsg = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions")
        {
            Content = JsonContent.Create(new ConfigurePlantPositionsRequest("Generate", 10, preview!.LayoutSnapshotToken))
        };

        Task<HttpResponseMessage>? sendTask = null;
        using var addRangeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Task? addRangeWait = null;
        OperationCanceledException? thrown = null;

        try
        {
            sendTask = Task.Run(async () => await coordinatedClient.SendAsync(requestMsg, cts.Token));

            // 1. Bounded wait for AddRange invocation; observe if sendTask faults or terminates early
            addRangeWait = addRangeInvokedSemaphore.WaitAsync(addRangeCts.Token);

            var completedFirst = await Task.WhenAny(addRangeWait, sendTask);
            if (completedFirst == sendTask && !addRangeWait.IsCompletedSuccessfully)
            {
                await addRangeCts.CancelAsync();
                HttpResponseMessage? earlyResp = null;
                try
                {
                    earlyResp = await sendTask;
                }
                catch (Exception ex)
                {
                    Assert.Fail($"Request terminated early before reaching AddRange with exception: {ex.GetType().Name} - {ex.Message}");
                }

                Assert.Fail($"Request completed early with status {earlyResp?.StatusCode} instead of reaching AddRange.");
            }

            // Always await addRangeWait to ensure successful handshake and observe any cancellation/fault within 5s deadline
            await addRangeWait;

            // 2. Client SendAsync throws OperationCanceledException
            try
            {
                var unexpectedResp = await sendTask;
                Assert.Fail($"Request unexpectedly completed with status {unexpectedResp.StatusCode} instead of being cancelled.");
            }
            catch (OperationCanceledException ex)
            {
                thrown = ex;
            }

            // 3. Bounded wait for server-side rollback completion handshake
            var rollbackFinished = await rollbackCompletedSemaphore.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(rollbackFinished, Is.True, "Server transaction rollback must complete within deadline.");

            // 4. Verify uncommitted state: 0 positions and 0 audits written
            using var verifyScope = _factory.Services.CreateScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var count = await db.PlantPositions.CountAsync(p => p.PlantingRowId == row.Id);
            var auditCount = await db.ChangeHistories.CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == ownerId);

            Assert.Multiple(() =>
            {
                Assert.That(thrown, Is.Not.Null, "Expected OperationCanceledException when in-flight request was cancelled.");
                Assert.That(scopeAcquired, Is.True, "Spatial transaction scope must be acquired before in-flight cancellation.");
                Assert.That(rollbackObserved, Is.True, "Spatial transaction scope RollbackAsync must be invoked on cancellation.");
                Assert.That(count, Is.EqualTo(0), "No positions should be committed after in-flight cancellation.");
                Assert.That(auditCount, Is.EqualTo(0), "No audit records should be committed after in-flight cancellation.");
            });
        }
        finally
        {
            // Failure path cleanup: cancel in-flight request cts so background server operation does not continue or commit
            if (!cts.IsCancellationRequested)
            {
                try { await cts.CancelAsync(); } catch (Exception) { }
            }

            if (!addRangeCts.IsCancellationRequested)
            {
                try { await addRangeCts.CancelAsync(); } catch (Exception) { }
            }

            if (addRangeWait != null && !addRangeWait.IsCompleted)
            {
                try { await addRangeWait; } catch (Exception) { }
            }

            if (scopeAcquired && !rollbackObserved)
            {
                try { await rollbackCompletedSemaphore.WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception) { }
            }

            if (sendTask != null && !sendTask.IsCompleted)
            {
                try { await sendTask; } catch (Exception) { }
            }
        }
    }

    private static async Task<bool> WaitForBlockingLockAsync(
        SqlConnection monitorConn,
        int writerSpid,
        int readerSpid,
        TimeSpan timeout,
        CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var sw = Stopwatch.StartNew();

        while (sw.Elapsed < timeout)
        {
            cts.Token.ThrowIfCancellationRequested();
            var remaining = timeout - sw.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            using var cmd = monitorConn.CreateCommand();
            cmd.CommandTimeout = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
            cmd.CommandText = @"
                SELECT COUNT(1)
                FROM sys.dm_os_waiting_tasks
                WHERE session_id = @writerSpid
                  AND blocking_session_id = @readerSpid
                  AND wait_type LIKE 'LCK[_]%';";

            var pWriter = cmd.Parameters.Add("@writerSpid", SqlDbType.Int);
            pWriter.Value = writerSpid;
            var pReader = cmd.Parameters.Add("@readerSpid", SqlDbType.Int);
            pReader.Value = readerSpid;

            try
            {
                var result = await cmd.ExecuteScalarAsync(cts.Token);
                var count = Convert.ToInt32(result, CultureInfo.InvariantCulture);
                if (count > 0)
                {
                    return true;
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                break;
            }

            var delay = TimeSpan.FromMilliseconds(25);
            if (delay > remaining)
            {
                delay = remaining;
            }

            try
            {
                await Task.Delay(delay, cts.Token);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                break;
            }
        }

        return false;
    }

    [Test]
    public async Task Overlapping_WhenConcurrentWriterModifiesRowDuringSerializableRead_LockCoordinationPreservesSnapshotCoherence()
    {
        var (_, orchard, zone, row, ownerId) = await SetupOwnerHierarchyAsync();

        // 1. Seed 1 initial position: code 1 at (105.72, 10.02)
        Guid initialPositionId;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p1 = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(105.72, 10.02)));
            db.PlantPositions.Add(p1);
            await db.SaveChangesAsync();
            initialPositionId = p1.Id;
        }

        var connStr = _factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection")!;
        await using var monitorConn = new SqlConnection(connStr);
        await monitorConn.OpenAsync();

        // Pause at the final preview lookup after row geometry and positions have been read.
        const string previewReadTrigger = "[LifecycleStatus]";

        // --- Scenario 1: Child Position Coordinate Correction Interleaving (Preview) ---
        // Verifies that a concurrent writer modifying an existing position's coordinates is physically blocked by SQL Server
        // during an active serializable read, and snapshot coherence is preserved before writer commit.
        using (var interceptor1 = new TestReadCoordinationInterceptor(previewReadTrigger))
        {
            var optionsBuilder1 = new DbContextOptionsBuilder<ApplicationDbContext>();
            optionsBuilder1.UseSqlServer(connStr, sql =>
            {
                sql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                sql.UseNetTopologySuite();
            });
            optionsBuilder1.AddInterceptors(interceptor1);

            await using var readerDb1 = new ApplicationDbContext(optionsBuilder1.Options);
            await readerDb1.Database.OpenConnectionAsync();
            var readerConn1 = (SqlConnection)readerDb1.Database.GetDbConnection();
            int readerSpid1;
            using (var cmd = readerConn1.CreateCommand())
            {
                cmd.CommandText = "SELECT @@SPID;";
                readerSpid1 = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            }

            var productionQueries1 = new PlantPositionQueries(readerDb1);

            using var writeScope1 = _factory.Services.CreateScope();
            var writeDb1 = writeScope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await writeDb1.Database.OpenConnectionAsync();
            var writerConn1 = (SqlConnection)writeDb1.Database.GetDbConnection();
            int writerSpid1;
            using (var cmd = writerConn1.CreateCommand())
            {
                cmd.CommandText = "SELECT @@SPID;";
                writerSpid1 = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            }

            var p1ToUpdate = await writeDb1.PlantPositions.FirstAsync(p => p.Id == initialPositionId);
            p1ToUpdate.UpdateCoordinates(GeometryFactory.CreatePoint(new Coordinate(105.725, 10.025)));

            using var writerStartedSemaphore1 = new SemaphoreSlim(0, 1);
            Task<Result<RowPreviewSnapshot>>? queryTask1 = null;
            Task? writerSaveTask1 = null;

            try
            {
                queryTask1 = Task.Run(async () =>
                    await productionQueries1.GetRowPreviewSnapshotAsync(orchard.Id, zone.Id, row.Id, ownerId));

                using var readerCts1 = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var readerWait1 = interceptor1.WaitForReaderExecutedAsync(readerCts1.Token);
                var firstReader1 = await Task.WhenAny(readerWait1, queryTask1);
                if (firstReader1 == queryTask1)
                {
                    await queryTask1;
                    Assert.Fail("Reader preview query 1 finished unexpectedly before reaching read coordination interceptor.");
                }
                await readerWait1;

                writerSaveTask1 = Task.Run(async () =>
                {
                    writerStartedSemaphore1.Release();
                    await writeDb1.SaveChangesAsync();
                });

                using var writerCts1 = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var writerWait1 = writerStartedSemaphore1.WaitAsync(writerCts1.Token);
                var firstWriter1 = await Task.WhenAny(writerWait1, writerSaveTask1);
                if (firstWriter1 == writerSaveTask1)
                {
                    await writerSaveTask1;
                    Assert.Fail("Writer coordinate update 1 finished unexpectedly before signaling writerStartedSemaphore.");
                }
                await writerWait1;

                var isBlocked1 = await WaitForBlockingLockAsync(monitorConn, writerSpid1, readerSpid1, TimeSpan.FromSeconds(5));
                Assert.That(isBlocked1, Is.True,
                    $"Concurrent child position update writer (SPID {writerSpid1}) must be physically blocked in SQL Server by reader (SPID {readerSpid1}) on Serializable locks.");
            }
            finally
            {
                interceptor1.ReleaseReader();
                if (queryTask1 != null)
                {
                    try { await queryTask1; } catch { }
                }
                if (writerSaveTask1 != null)
                {
                    try { await writerSaveTask1; } catch { }
                }
            }

            var snapshotResult1 = await queryTask1;
            Assert.That(snapshotResult1.IsSuccess, Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(snapshotResult1.Value.ExistingPositions, Has.Count.EqualTo(1));
                Assert.That(snapshotResult1.Value.ExistingPositions[0].Coordinates.X, Is.EqualTo(105.72).Within(1e-6),
                    "Preview snapshot must preserve pre-update coordinates under Serializable isolation.");
            });

            await writerSaveTask1;

            using (var verifyScope1 = _factory.Services.CreateScope())
            {
                var verifyDb1 = verifyScope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var p1After = await verifyDb1.PlantPositions.FirstAsync(p => p.Id == initialPositionId);
                Assert.That(p1After.Coordinates.X, Is.EqualTo(105.725).Within(1e-6),
                    "Child position coordinates must commit successfully after reader transaction completes.");
            }
        }

        // --- Scenario 2: Row Geometry Update Interleaving (Preview) ---
        // Verifies that a concurrent writer modifying the row geometry is physically blocked by SQL Server
        // during an active serializable read, and row geometry snapshot coherence is preserved before writer commit.
        using (var interceptor2 = new TestReadCoordinationInterceptor(previewReadTrigger))
        {
            var optionsBuilder2 = new DbContextOptionsBuilder<ApplicationDbContext>();
            optionsBuilder2.UseSqlServer(connStr, sql =>
            {
                sql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                sql.UseNetTopologySuite();
            });
            optionsBuilder2.AddInterceptors(interceptor2);

            await using var readerDb2 = new ApplicationDbContext(optionsBuilder2.Options);
            await readerDb2.Database.OpenConnectionAsync();
            var readerConn2 = (SqlConnection)readerDb2.Database.GetDbConnection();
            int readerSpid2;
            using (var cmd = readerConn2.CreateCommand())
            {
                cmd.CommandText = "SELECT @@SPID;";
                readerSpid2 = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            }

            var productionQueries2 = new PlantPositionQueries(readerDb2);

            using var writeScope2 = _factory.Services.CreateScope();
            var writeDb2 = writeScope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await writeDb2.Database.OpenConnectionAsync();
            var writerConn2 = (SqlConnection)writeDb2.Database.GetDbConnection();
            int writerSpid2;
            using (var cmd = writerConn2.CreateCommand())
            {
                cmd.CommandText = "SELECT @@SPID;";
                writerSpid2 = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            }

            var rowToUpdate = await writeDb2.PlantingRows.FirstAsync(r => r.Id == row.Id);
            var updatedLine = GeometryFactory.CreateLineString([
                new Coordinate(105.72, 10.02),
                new Coordinate(105.78, 10.02)
            ]);
            rowToUpdate.UpdateGeometry(updatedLine);

            using var writerStartedSemaphore2 = new SemaphoreSlim(0, 1);
            Task<Result<RowPreviewSnapshot>>? queryTask2 = null;
            Task? writerSaveTask2 = null;

            try
            {
                queryTask2 = Task.Run(async () =>
                    await productionQueries2.GetRowPreviewSnapshotAsync(orchard.Id, zone.Id, row.Id, ownerId));

                using var readerCts2 = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var readerWait2 = interceptor2.WaitForReaderExecutedAsync(readerCts2.Token);
                var firstReader2 = await Task.WhenAny(readerWait2, queryTask2);
                if (firstReader2 == queryTask2)
                {
                    await queryTask2;
                    Assert.Fail("Reader preview query 2 finished unexpectedly before reaching read coordination interceptor.");
                }
                await readerWait2;

                writerSaveTask2 = Task.Run(async () =>
                {
                    writerStartedSemaphore2.Release();
                    await writeDb2.SaveChangesAsync();
                });

                using var writerCts2 = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var writerWait2 = writerStartedSemaphore2.WaitAsync(writerCts2.Token);
                var firstWriter2 = await Task.WhenAny(writerWait2, writerSaveTask2);
                if (firstWriter2 == writerSaveTask2)
                {
                    await writerSaveTask2;
                    Assert.Fail("Writer row geometry update 2 finished unexpectedly before signaling writerStartedSemaphore.");
                }
                await writerWait2;

                var isBlocked2 = await WaitForBlockingLockAsync(monitorConn, writerSpid2, readerSpid2, TimeSpan.FromSeconds(5));
                Assert.That(isBlocked2, Is.True,
                    $"Concurrent row geometry update writer (SPID {writerSpid2}) must be physically blocked in SQL Server by reader (SPID {readerSpid2}) on Serializable locks.");
            }
            finally
            {
                interceptor2.ReleaseReader();
                if (queryTask2 != null)
                {
                    try { await queryTask2; } catch { }
                }
                if (writerSaveTask2 != null)
                {
                    try { await writerSaveTask2; } catch { }
                }
            }

            var snapshotResult2 = await queryTask2;
            Assert.That(snapshotResult2.IsSuccess, Is.True);
            Assert.That(snapshotResult2.Value.RowLineGeometry.Coordinates[^1].X, Is.EqualTo(105.74).Within(1e-6),
                "Preview snapshot must preserve pre-update row geometry coordinates under Serializable isolation.");

            await writerSaveTask2;

            using (var verifyScope2 = _factory.Services.CreateScope())
            {
                var verifyDb2 = verifyScope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var rowAfter = await verifyDb2.PlantingRows.FirstAsync(r => r.Id == row.Id);
                Assert.That(rowAfter.RowLineGeometry.Coordinates[^1].X, Is.EqualTo(105.78).Within(1e-6),
                    "Row geometry must commit successfully after reader transaction completes.");
            }
        }

        // --- Scenario 3: Phantom Position Insertion Interleaving (GET query) ---
        // Verifies that a concurrent writer inserting a phantom position is physically blocked by SQL Server
        // during an active serializable GET query, and GET list snapshot coherence is preserved before writer commit.
        using (var interceptor3 = new TestReadCoordinationInterceptor("PositionCode"))
        {
            var optionsBuilder3 = new DbContextOptionsBuilder<ApplicationDbContext>();
            optionsBuilder3.UseSqlServer(connStr, sql =>
            {
                sql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                sql.UseNetTopologySuite();
            });
            optionsBuilder3.AddInterceptors(interceptor3);

            await using var readerDb3 = new ApplicationDbContext(optionsBuilder3.Options);
            await readerDb3.Database.OpenConnectionAsync();
            var readerConn3 = (SqlConnection)readerDb3.Database.GetDbConnection();
            int readerSpid3;
            using (var cmd = readerConn3.CreateCommand())
            {
                cmd.CommandText = "SELECT @@SPID;";
                readerSpid3 = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            }

            var productionQueries3 = new PlantPositionQueries(readerDb3);

            using var writeScope3 = _factory.Services.CreateScope();
            var writeDb3 = writeScope3.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await writeDb3.Database.OpenConnectionAsync();
            var writerConn3 = (SqlConnection)writeDb3.Database.GetDbConnection();
            int writerSpid3;
            using (var cmd = writerConn3.CreateCommand())
            {
                cmd.CommandText = "SELECT @@SPID;";
                writerSpid3 = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            }

            var p2Phantom = PlantPosition.Create(row.Id, 2, GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03)));
            writeDb3.PlantPositions.Add(p2Phantom);

            using var writerStartedSemaphore3 = new SemaphoreSlim(0, 1);
            Task<Result<PlantPositionListResponse>>? getTask3 = null;
            Task? writerSaveTask3 = null;

            try
            {
                getTask3 = Task.Run(async () =>
                    await productionQueries3.GetPositionsListAsync(orchard.Id, zone.Id, row.Id, ownerId));

                using var readerCts3 = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var readerWait3 = interceptor3.WaitForReaderExecutedAsync(readerCts3.Token);
                var firstReader3 = await Task.WhenAny(readerWait3, getTask3);
                if (firstReader3 == getTask3)
                {
                    await getTask3;
                    Assert.Fail("GET reader query 3 finished unexpectedly before reaching read coordination interceptor.");
                }
                await readerWait3;

                writerSaveTask3 = Task.Run(async () =>
                {
                    writerStartedSemaphore3.Release();
                    await writeDb3.SaveChangesAsync();
                });

                using var writerCts3 = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var writerWait3 = writerStartedSemaphore3.WaitAsync(writerCts3.Token);
                var firstWriter3 = await Task.WhenAny(writerWait3, writerSaveTask3);
                if (firstWriter3 == writerSaveTask3)
                {
                    await writerSaveTask3;
                    Assert.Fail("Writer phantom insert 3 finished unexpectedly before signaling writerStartedSemaphore.");
                }
                await writerWait3;

                var isBlocked3 = await WaitForBlockingLockAsync(monitorConn, writerSpid3, readerSpid3, TimeSpan.FromSeconds(5));
                Assert.That(isBlocked3, Is.True,
                    $"Concurrent phantom insert writer (SPID {writerSpid3}) must be physically blocked in SQL Server by GET reader (SPID {readerSpid3}) on Serializable range locks.");
            }
            finally
            {
                interceptor3.ReleaseReader();
                if (getTask3 != null)
                {
                    try { await getTask3; } catch { }
                }
                if (writerSaveTask3 != null)
                {
                    try { await writerSaveTask3; } catch { }
                }
            }

            var getResult = await getTask3;
            Assert.That(getResult.IsSuccess, Is.True);
            Assert.That(getResult.Value.Positions, Has.Count.EqualTo(1),
                "GET query must see only 1 position before phantom writer commits.");

            await writerSaveTask3;

            using (var verifyScopeFinal = _factory.Services.CreateScope())
            {
                var verifyDbFinal = verifyScopeFinal.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var finalCount = await verifyDbFinal.PlantPositions.CountAsync(p => p.PlantingRowId == row.Id);
                Assert.That(finalCount, Is.EqualTo(2),
                    "Second position must commit successfully after GET query transaction completed.");
            }
        }
    }

    [Test]
    public async Task InactiveOrchard_Returns409OrchardInactive()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Deactivate orchard in database
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbOrchard = await db.MemberOrchards.FindAsync(orchard.Id);
            dbOrchard!.Deactivate("Testing orchard inactivity");
            await db.SaveChangesAsync();
        }

        // Preview -> 409 Conflict with OrchardInactive
        var previewResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var pCode = await ReadErrorCodeAsync(previewResp);
        Assert.That(pCode, Is.EqualTo(MemberOrchardErrors.OrchardInactive.Code));

        // Configure -> 409 Conflict with OrchardInactive
        var configResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var cCode = await ReadErrorCodeAsync(configResp);
        Assert.That(cCode, Is.EqualTo(MemberOrchardErrors.OrchardInactive.Code));
    }

    [Test]
    public async Task Unauthenticated_Returns401Unauthorized()
    {
        var (_, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();
        var unauthClient = _factory.CreateClient();

        var getResp = await unauthClient.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var previewResp = await unauthClient.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/preview",
            new PreviewPlantPositionsRequest("Generate", 2));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var configResp = await unauthClient.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var patchResp = await unauthClient.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{Guid.NewGuid()}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.5, 10.5), Convert.ToBase64String(new byte[8])));
        Assert.That(patchResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task MalformedInputs_Returns400ValidationErrors()
    {
        var (client, orchard, zone, row, _) = await SetupOwnerHierarchyAsync();

        // Configure with malformed token (contains invalid base64url characters)
        var configResp1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("Generate", 2, "AAAA+AAAA/AAAA=AAAAAAAAAAAAAAAAAAAAAAAAAAA"));
        Assert.That(configResp1.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Configure with invalid mode
        var configResp2 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions",
            new ConfigurePlantPositionsRequest("InvalidMode", 2, new string('A', 43)));
        Assert.That(configResp2.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // PATCH with invalid RowVersion (not 8 bytes base64)
        var patchResp = await client.PatchAsJsonAsync(
            $"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{row.Id}/positions/{Guid.NewGuid()}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.5, 10.5), "invalid-row-version"));
        Assert.That(patchResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public void SerializationMeasurement_AcrossAllResponsesWithG17Coordinates_MeasuresActualPayloadBytes()
    {
        // 1. GET Response: 2000 positions with G17 coordinates
        var getPositions = new List<PlantPositionListItemDto>(2000);
        var baseCoordinate = new PositionCoordinatesDto(105.123456789012345, 10.123456789012345);
        var dummyRowVersion = Convert.ToBase64String([1, 2, 3, 4, 5, 6, 7, 8]);

        for (int i = 1; i <= 2000; i++)
        {
            getPositions.Add(new PlantPositionListItemDto(
                Guid.NewGuid(),
                i,
                baseCoordinate,
                true,
                dummyRowVersion));
        }

        var getResponse = new PlantPositionListResponse(Guid.NewGuid(), 2000, getPositions);
        var getBytes = JsonSerializer.SerializeToUtf8Bytes(getResponse, JsonOptions);

        // 2. Preview Response: 2000 candidate positions with G17 coordinates and bounding box
        var previewPositions = new List<PositionPreviewDto>(2000);
        for (int i = 1; i <= 2000; i++)
        {
            previewPositions.Add(new PositionPreviewDto(
                i,
                baseCoordinate,
                (double)i,
                "InplaceUpdate",
                Guid.NewGuid()));
        }

        var bbox = new PlantPositionBoundingBoxDto(105.1, 10.1, 105.9, 10.9);
        var previewResponse = new PlantPositionPreviewResponse(
            "Generate",
            2000,
            new string('A', 43),
            previewPositions,
            0,
            [],
            false,
            false,
            bbox);
        var previewBytes = JsonSerializer.SerializeToUtf8Bytes(previewResponse, JsonOptions);

        // 3. Configure Response: 2000 total state positions
        var totalStatePositions = new List<PlantPositionTotalStateDto>(2000);
        for (int i = 1; i <= 2000; i++)
        {
            totalStatePositions.Add(new PlantPositionTotalStateDto(
                Guid.NewGuid(),
                i,
                baseCoordinate,
                dummyRowVersion,
                false,
                "Updated"));
        }

        var configResponse = new ConfigurePlantPositionsResponse(
            Guid.NewGuid(),
            "Generate",
            2000,
            dummyRowVersion,
            totalStatePositions);
        var configBytes = JsonSerializer.SerializeToUtf8Bytes(configResponse, JsonOptions);

        // 4. PATCH Response: single position response
        var patchResponse = new PlantPositionResponse(
            Guid.NewGuid(),
            1,
            baseCoordinate,
            dummyRowVersion,
            false);
        var patchBytes = JsonSerializer.SerializeToUtf8Bytes(patchResponse, JsonOptions);

        // Record actual measured payload bytes
        TestContext.Out.WriteLine($"Measured Serialization Size - GET (2000 positions, G17 coords): {getBytes.Length:N0} bytes");
        TestContext.Out.WriteLine($"Measured Serialization Size - Preview (2000 candidates, G17 coords): {previewBytes.Length:N0} bytes");
        TestContext.Out.WriteLine($"Measured Serialization Size - Configure (2000 total state, G17 coords): {configBytes.Length:N0} bytes");
        TestContext.Out.WriteLine($"Measured Serialization Size - PATCH (1 position, G17 coords): {patchBytes.Length:N0} bytes");

        Assert.Multiple(() =>
        {
            // Verify round-trip accuracy of G17 coordinate precision
            var deserializedGet = JsonSerializer.Deserialize<PlantPositionListResponse>(getBytes, JsonOptions);
            Assert.That(deserializedGet, Is.Not.Null);
            Assert.That(deserializedGet!.Positions, Has.Count.EqualTo(2000));
            Assert.That(deserializedGet.Positions[0].Coordinates.Longitude, Is.EqualTo(105.123456789012345).Within(1e-15));

            var deserializedPreview = JsonSerializer.Deserialize<PlantPositionPreviewResponse>(previewBytes, JsonOptions);
            Assert.That(deserializedPreview, Is.Not.Null);
            Assert.That(deserializedPreview!.Positions, Has.Count.EqualTo(2000));
            Assert.That(deserializedPreview.Positions[0].Coordinates.Latitude, Is.EqualTo(10.123456789012345).Within(1e-15));

            var deserializedConfig = JsonSerializer.Deserialize<ConfigurePlantPositionsResponse>(configBytes, JsonOptions);
            Assert.That(deserializedConfig, Is.Not.Null);
            Assert.That(deserializedConfig!.Positions, Has.Count.EqualTo(2000));

            var deserializedPatch = JsonSerializer.Deserialize<PlantPositionResponse>(patchBytes, JsonOptions);
            Assert.That(deserializedPatch, Is.Not.Null);
            Assert.That(deserializedPatch!.Coordinates.Longitude, Is.EqualTo(105.123456789012345).Within(1e-15));
        });
    }
}
