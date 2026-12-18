using System.Globalization;
using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI2PositionsMapRegHistoryParityGapTests
{
    // =========================================================================
    // GROUP 2: Orchard Map (IT-MAP-005 .. IT-MAP-019)
    // =========================================================================

    [Test]
    public async Task OrchardMap_GetMap_ProjectsActiveEndedAndEmptyPositionCurrentPlantOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded1 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var pos2Id = await SeedEmptyPositionOnSameRowAsync(seeded1.PositionId, 2, 106.16, 10.16);
        var pos3EmptyId = await SeedEmptyPositionOnSameRowAsync(seeded1.PositionId, 3, 106.17, 10.17);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var today = PlantSpatialSeeder.VietnamToday();
            var endedPlant = Plant.CreateHistorical(pos2Id, seeded1.VarietyId, today.AddDays(-20), PlantLifecycleStatus.Dead, today.AddDays(-2), today, "Died.").Value;
            db.Plants.Add(endedPlant);
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var response = await ownerClient.GetAsync("/api/orchardmap");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var map = doc.RootElement;
        var zones = map.GetProperty("zones").EnumerateArray().ToArray();
        var rows = map.GetProperty("rows").EnumerateArray().ToArray();
        var positions = map.GetProperty("positions").EnumerateArray().ToArray();
        var p1 = positions.Single(p => p.GetProperty("id").GetGuid() == seeded1.PositionId);
        var p2 = positions.Single(p => p.GetProperty("id").GetGuid() == pos2Id);
        var p3 = positions.Single(p => p.GetProperty("id").GetGuid() == pos3EmptyId);
        int[] expectedPositionCodes = [1, 2, 3];

        Assert.Multiple(() =>
        {
            Assert.That(zones, Is.Not.Empty);
            Assert.That(rows, Is.Not.Empty);
            Assert.That(positions.Select(p => p.GetProperty("positionCode").GetInt32()), Is.EquivalentTo(expectedPositionCodes));

            var cp1 = p1.GetProperty("currentPlant");
            string[] retiredKeys = ["orchardCode", "zoneCode", "rowCode", "fruitTypeCode", "varietyCode"];
            var nodes = new[] { map, cp1 }.Concat(zones).Concat(rows).Concat(positions);
            foreach (var node in nodes)
            {
                Assert.That(node.EnumerateObject().Select(p => p.Name), Has.None.Matches<string>(retiredKeys.Contains));
            }

            Assert.That(cp1.ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(cp1.GetProperty("id").GetGuid(), Is.EqualTo(seeded1.PlantId));
            Assert.That(cp1.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded1.VarietyId));
            Assert.That(cp1.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(cp1.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(cp1.GetProperty("plantingDate").GetString(), Is.EqualTo(seeded1.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

            Assert.That(p2.GetProperty("currentPlant").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(p3.GetProperty("currentPlant").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_InactiveOrchard_Returns200WithFullGeometry()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var response = await ownerClient.GetAsync("/api/orchardmap");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(seeded.OrchardId));
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("Inactive"));
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("boundary").ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(1));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(1));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_ReadOnlyIdempotent_Preserves8TablesAndExecutesZeroDml()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        var observer = new ReadOnlySqlCommandObserver();
        using var observedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<IInterceptor>(observer);
            });
        });

        string preSnapshot;
        using (var scope = observedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            preSnapshot = await CaptureEightTablesSnapshotJsonAsync(db);
        }

        using var obsClient = CreateBearerClient(owner.Token, observedFactory);
        observer.Reset();

        using var respA = await obsClient.GetAsync("/api/orchardmap");
        Assert.That(respA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payloadA = await respA.Content.ReadAsStringAsync();

        using var respB = await obsClient.GetAsync("/api/orchardmap");
        Assert.That(respB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payloadB = await respB.Content.ReadAsStringAsync();

        using var respFiltered1 = await obsClient.GetAsync("/api/orchardmap?layers=Zones&layers=Positions");
        Assert.That(respFiltered1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var respFiltered2 = await obsClient.GetAsync("/api/orchardmap?minLongitude=106.0&minLatitude=10.0&maxLongitude=106.5&maxLatitude=10.5");
        Assert.That(respFiltered2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        Assert.Multiple(() =>
        {
            Assert.That(payloadB, Is.EqualTo(payloadA));
            Assert.That(observer.DmlStatements, Is.Empty, "GET /api/orchardmap must execute zero INSERT/UPDATE/DELETE/MERGE commands.");
        });

        using (var scope = observedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var postSnapshot = await CaptureEightTablesSnapshotJsonAsync(db);
            Assert.That(postSnapshot, Is.EqualTo(preSnapshot));
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_AuthGuards_Anonymous401_AdminCoopRepAndSyntheticNonOwner403()
    {
        using var anonResp = await _client.GetAsync("/api/orchardmap");
        await AssertProblemDetailsCodeAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var coopUser = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var synthToken = CreateSyntheticPrincipalToken("SyntheticNonOwner");

        string[] nonOwnerTokens = [adminToken, coopUser.Token, synthToken];
        foreach (var token in nonOwnerTokens)
        {
            using var nonOwnerClient = CreateBearerClient(token);
            using var resp = await nonOwnerClient.GetAsync("/api/orchardmap");
            await AssertProblemDetailsCodeAsync(resp, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_InvalidLayerAndNonNumericCoordinate_Return400InvalidInputType()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var badLayer = await ownerClient.GetAsync("/api/orchardmap?layers=Trees");
        await AssertValidationProblemAsync(badLayer, ("layers", "Common.InvalidInputType"));

        using var badLon = await ownerClient.GetAsync("/api/orchardmap?minLongitude=not-a-number");
        await AssertValidationProblemAsync(badLon, ("minLongitude", "Common.InvalidInputType"));
    }

    [Test]
    public async Task OrchardMap_GetMap_IncompleteBoundingBox_Returns400RequiredCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var oneCoord = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1");
        await AssertValidationProblemAsync(oneCoord,
            ("minLatitude", "OrchardMap.MinLatitude.Required"),
            ("maxLongitude", "OrchardMap.MaxLongitude.Required"),
            ("maxLatitude", "OrchardMap.MaxLatitude.Required"));

        using var twoCoords = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1&minLatitude=10.1");
        using var twoDoc = await AssertProblemDetailsAsync(twoCoords, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var twoCodes = ReadValidationCodes(twoDoc);
        Assert.Multiple(() =>
        {
            Assert.That(twoCodes, Does.Contain("OrchardMap.MaxLongitude.Required"));
            Assert.That(twoCodes, Does.Contain("OrchardMap.MaxLatitude.Required"));
            Assert.That(twoCodes, Does.Not.Contain("OrchardMap.MinLatitude.Required"));
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_CoordinateRangeAndOrderingBounds_Return400ValidationCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var rangeLon = await ownerClient.GetAsync("/api/orchardmap?minLongitude=-185&minLatitude=10.1&maxLongitude=106.4&maxLatitude=10.4");
        await AssertValidationProblemAsync(rangeLon, ("minLongitude", "OrchardMap.MinLongitude.OutOfRange"));

        using var orderLon = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.5&minLatitude=10.1&maxLongitude=106.1&maxLatitude=10.4");
        await AssertValidationProblemAsync(orderLon, ("maxLongitude", "OrchardMap.MaxLongitude.OutOfRange"));

        using var orderLat = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1&minLatitude=10.5&maxLongitude=106.4&maxLatitude=10.1");
        await AssertValidationProblemAsync(orderLat, ("maxLatitude", "OrchardMap.MaxLatitude.OutOfRange"));
    }

    [Test]
    public async Task OrchardMap_GetMap_LayerCapacityCaps_501Zones_2001Rows_5001Positions_OrdersAndTruncates()
    {
        // 1. Zones cap: 501 -> returns 500 ordered by name, then ID.
        var ownerZones = await _client.CreateAndLoginUserAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);

            var orchard = MemberOrchard.Create($"Cap Zones Orchard {ownerZones.UserId:N}", "Address", ownerId: ownerZones.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
#endif
            await db.SaveChangesAsync();

            for (var i = 0; i < 501; i++)
            {
                var x = 106.0 + ((i % 30) * 0.002);
                var y = 10.0 + ((i / 30) * 0.002);
                var zone = Zone.Create(orchard.Id, $"Zone {500 - i:D3}", CreatePolygon(x, y, x + 0.001, y + 0.001));
                db.Zones.Add(zone);
#if !NAME_KEY_DROP
                db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN-{i:D3}";
#endif
                if ((i + 1) % 50 == 0 || i == 500)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var zonesClient = CreateBearerClient(ownerZones.Token);
        using var zonesResp = await zonesClient.GetAsync("/api/orchardmap?layers=Zones");
        Assert.That(zonesResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var zDoc = JsonDocument.Parse(await zonesResp.Content.ReadAsStringAsync()))
        {
            var zones = zDoc.RootElement.GetProperty("zones").EnumerateArray().ToList();
            var zTruncated = zDoc.RootElement.GetProperty("truncatedLayers").EnumerateArray().Select(e => e.GetString()).ToList();
            var expectedZoneNames = Enumerable.Range(0, 500).Select(i => $"Zone {i:D3}").ToList();

            Assert.Multiple(() =>
            {
                Assert.That(zones, Has.Count.EqualTo(500));
                Assert.That(zTruncated, Is.EqualTo(_truncatedZonesOnly));
                Assert.That(zones.Select(z => z.GetProperty("zoneName").GetString()).ToList(), Is.EqualTo(expectedZoneNames));
                Assert.That(zones.Any(z => z.TryGetProperty("zoneCode", out _)), Is.False);
            });
        }

        // 2. Rows cap: 2001 -> returns 2000 ordered by name, then ID.
        var ownerRows = await _client.CreateAndLoginUserAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);

            var orchard = MemberOrchard.Create($"Cap Rows Orchard {ownerRows.UserId:N}", "Address", ownerId: ownerRows.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            var zone = Zone.Create(orchard.Id, "Zone 1", CreatePolygon(106.05, 10.05, 106.95, 10.95));
            await db.AddRangeAsync(orchard, zone);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-001";
#endif
            await db.SaveChangesAsync();

            for (var i = 0; i < 2001; i++)
            {
                var y = 10.1 + (i * 0.0002);
                var row = PlantingRow.Create(zone.Id, $"Row {2000 - i:D4}", CreateLineString(106.1, y, 106.9, y));
                db.PlantingRows.Add(row);
#if !NAME_KEY_DROP
                db.Entry(row).Property<string>("RowCode").CurrentValue = $"ROW-{i:D4}";
#endif
                if ((i + 1) % 250 == 0 || i == 2000)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var rowsClient = CreateBearerClient(ownerRows.Token);
        using var rowsResp = await rowsClient.GetAsync("/api/orchardmap?layers=Rows");
        Assert.That(rowsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var rDoc = JsonDocument.Parse(await rowsResp.Content.ReadAsStringAsync()))
        {
            var rows = rDoc.RootElement.GetProperty("rows").EnumerateArray().ToList();
            var rTruncated = rDoc.RootElement.GetProperty("truncatedLayers").EnumerateArray().Select(e => e.GetString()).ToList();
            var expectedRowNames = Enumerable.Range(0, 2000).Select(i => $"Row {i:D4}").ToList();

            Assert.Multiple(() =>
            {
                Assert.That(rows, Has.Count.EqualTo(2000));
                Assert.That(rTruncated, Is.EqualTo(_truncatedRowsOnly));
                Assert.That(rows.Select(r => r.GetProperty("rowName").GetString()).ToList(), Is.EqualTo(expectedRowNames));
                Assert.That(rows.Any(r => r.TryGetProperty("rowCode", out _)), Is.False);
            });
        }

        // 3. Positions cap: 5001 -> returns 5000 ordered by PositionCode ASC, Id ASC + truncatedLayers = ["Positions"]
        var ownerPositions = await _client.CreateAndLoginUserAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);

            var orchard = MemberOrchard.Create($"Cap Pos Orchard {ownerPositions.UserId:N}", "Address", ownerId: ownerPositions.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            var zone = Zone.Create(orchard.Id, "Zone 1", CreatePolygon(106.05, 10.05, 106.95, 10.95));
            var row = PlantingRow.Create(zone.Id, "Row 1", CreateLineString(106.1, 10.1, 106.9, 10.1));
            await db.AddRangeAsync(orchard, zone, row);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-001";
            db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-0001";
#endif
            await db.SaveChangesAsync();

            for (var i = 1; i <= 5001; i++)
            {
                db.PlantPositions.Add(PlantPosition.Create(row.Id, i, CreatePoint(106.1 + (i * 0.0001), 10.1)));
                if (i % 500 == 0 || i == 5001)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var posClient = CreateBearerClient(ownerPositions.Token);
        using var posResp = await posClient.GetAsync("/api/orchardmap?layers=Positions");
        Assert.That(posResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var pDoc = JsonDocument.Parse(await posResp.Content.ReadAsStringAsync()))
        {
            var positions = pDoc.RootElement.GetProperty("positions").EnumerateArray().ToList();
            var pTruncated = pDoc.RootElement.GetProperty("truncatedLayers").EnumerateArray().Select(e => e.GetString()).ToList();
            var expectedPositionCodes = Enumerable.Range(1, 5000).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(positions, Has.Count.EqualTo(5000));
                Assert.That(pTruncated, Is.EqualTo(_truncatedPositionsOnly));
                Assert.That(positions.Select(p => p.GetProperty("positionCode").GetInt32()).ToList(), Is.EqualTo(expectedPositionCodes));
            });
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_ZoneCareAttentionIndicators_DueOverdueInProgressFutureCompletedCancelled()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var todayBefore = PlantSpatialSeeder.VietnamToday();

        var zoneIds = new List<Guid>(6);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"Zone Indicator Orchard {owner.UserId:N}", "Ben Tre", ownerId: owner.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"IND_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
#endif

            var zones = new List<Zone>(6);
            for (var i = 0; i < 6; i++)
            {
                var x = 106.1 + (i * 0.05);
                var zone = Zone.Create(orchard.Id, $"Zone {i + 1}", CreatePolygon(x, 10.1, x + 0.04, 10.2));
                zones.Add(zone);
                db.Zones.Add(zone);
#if !NAME_KEY_DROP
                db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN-{i + 1:D2}";
#endif
                zoneIds.Add(zone.Id);
            }

            var finding = Finding.Create(orchard.Id, todayBefore, InspectionScope.Zone, "Leaf blight.",
                affectedZoneId: zones[0].Id, affectedZone: zones[0]).Value;
            db.Findings.Add(finding);

            CareTask MakeZoneTask(int idx, DateOnly execDate, CareTaskStatus targetStatus)
            {
                var task = CareTask.CreateCorrective(
                    orchard.Id,
                    finding.Id,
                    "Treatment",
                    CareTaskTargetScope.Zone,
                    execDate,
                    finding: finding,
                    targetZoneId: zones[idx].Id,
                    targetZone: zones[idx]).Value;
                if (targetStatus != CareTaskStatus.Scheduled)
                {
                    db.Entry(task).Property(t => t.Status).CurrentValue = targetStatus;
                }

                return task;
            }

            await db.CareTasks.AddRangeAsync(
                MakeZoneTask(0, todayBefore, CareTaskStatus.Scheduled),
                MakeZoneTask(1, todayBefore.AddDays(-1), CareTaskStatus.Scheduled),
                MakeZoneTask(2, todayBefore, CareTaskStatus.InProgress),
                MakeZoneTask(3, todayBefore.AddDays(1), CareTaskStatus.Scheduled),
                MakeZoneTask(3, todayBefore.AddDays(1), CareTaskStatus.InProgress),
                MakeZoneTask(4, todayBefore, CareTaskStatus.Completed),
                MakeZoneTask(5, todayBefore, CareTaskStatus.Cancelled));

            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var response = await ownerClient.GetAsync("/api/orchardmap?layers=Zones");
        var todayAfter = PlantSpatialSeeder.VietnamToday();
        Assert.That(todayAfter, Is.EqualTo(todayBefore), "Host Vietnam date crossed midnight during indicator evaluation.");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var byZoneId = doc.RootElement.GetProperty("zones").EnumerateArray()
            .ToDictionary(z => z.GetProperty("id").GetGuid(), z => z.GetProperty("careAttentionCount").GetInt32());

        Assert.Multiple(() =>
        {
            Assert.That(byZoneId[zoneIds[0]], Is.EqualTo(1));
            Assert.That(byZoneId[zoneIds[1]], Is.EqualTo(1));
            Assert.That(byZoneId[zoneIds[2]], Is.EqualTo(1));
            Assert.That(byZoneId[zoneIds[3]], Is.Zero, "Both future Scheduled and future InProgress tasks must count zero.");
            Assert.That(byZoneId[zoneIds[4]], Is.Zero);
            Assert.That(byZoneId[zoneIds[5]], Is.Zero);
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_BoundingBoxIntersectionEdgeAndGlobalExtents()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        Guid cornerZoneId, edgeRowId, cornerPosId, outsidePosId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"BBox Orchard {owner.UserId:N}", "Address", ownerId: owner.UserId);
            orchard.UpdateBoundary(CreatePolygon(105.9, 9.9, 106.6, 10.6));

            // Corner & left-edge touching zone at (106.1, 10.1)
            var zone = Zone.Create(orchard.Id, "Edge Zone", CreatePolygon(106.0, 10.0, 106.1, 10.1));
            var outerZone = Zone.Create(orchard.Id, "Outer Zone", CreatePolygon(106.42, 10.42, 106.5, 10.5));

            // Row intersecting box edge at x=106.1
            var row = PlantingRow.Create(zone.Id, "Edge Row", CreateLineString(106.05, 10.10, 106.15, 10.10));
            var outerRow = PlantingRow.Create(outerZone.Id, "Outer Row", CreateLineString(106.43, 10.43, 106.49, 10.49));
            await db.AddRangeAsync(orchard, zone, outerZone, row, outerRow);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"BBOX_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
            db.Entry(outerZone).Property<string>("ZoneCode").CurrentValue = "ZN-OUT";
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-EDGE";
            db.Entry(outerRow).Property<string>("RowCode").CurrentValue = "ROW-OUT";
            db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-EDGE";
#endif

            var cornerPos = PlantPosition.Create(row.Id, 1, CreatePoint(106.1, 10.1));
            var outsidePos = PlantPosition.Create(outerRow.Id, 1, CreatePoint(106.45, 10.45));
            await db.PlantPositions.AddRangeAsync(cornerPos, outsidePos);

            await db.SaveChangesAsync();
            cornerZoneId = zone.Id;
            edgeRowId = row.Id;
            cornerPosId = cornerPos.Id;
            outsidePosId = outsidePos.Id;
        }

        using var ownerClient = CreateBearerClient(owner.Token);

        using var edgeResp = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1&minLatitude=10.1&maxLongitude=106.4&maxLatitude=10.4");
        Assert.That(edgeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var doc = JsonDocument.Parse(await edgeResp.Content.ReadAsStringAsync()))
        {
            var root = doc.RootElement;
            var zIds = root.GetProperty("zones").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
            var rIds = root.GetProperty("rows").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
            var pIds = root.GetProperty("positions").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
            Assert.Multiple(() =>
            {
                Guid[] expectedZoneIds = [cornerZoneId];
                Assert.That(zIds, Is.EqualTo(expectedZoneIds));
                Guid[] expectedRowIds = [edgeRowId];
                Assert.That(rIds, Is.EqualTo(expectedRowIds));
                Assert.That(pIds, Does.Contain(cornerPosId));
                Assert.That(pIds, Does.Not.Contain(outsidePosId));
            });
        }

        using var globalResp = await ownerClient.GetAsync("/api/orchardmap?minLongitude=-180&minLatitude=-90&maxLongitude=180&maxLatitude=90");
        Assert.That(globalResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var globalDoc = JsonDocument.Parse(await globalResp.Content.ReadAsStringAsync()))
        {
            var root = globalDoc.RootElement;
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(2));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(2));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(2));
            Assert.That(root.GetProperty("truncatedLayers").GetArrayLength(), Is.Zero);
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_OpenApiContract_OperationIdSchemasAndProblemJson()
    {
        using var openApiDoc = await FetchOpenApiDocumentAsync();
        var root = openApiDoc.RootElement;
        var mapOp = root.GetProperty("paths").GetProperty("/api/orchardmap").GetProperty("get");

        Assert.That(mapOp.GetProperty("operationId").GetString(), Is.EqualTo("OrchardMap_GetMap"));
        var responses = mapOp.GetProperty("responses");
        AssertOpenApiJsonResponse(responses, "200", nameof(OrchardMapResponse));
        foreach (var status in _openApiProblemStatuses404)
        {
            AssertOpenApiProblemJsonResponse(responses, status);
        }

        AssertOpenApiSchemaHasProperties(root, nameof(OrchardMapResponse), _orchardMapExpectedProps);
    }
}
