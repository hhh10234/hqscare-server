using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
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
    // GROUP 4: Plant Details and History (IT-PDH-001 .. IT-PDH-022)
    // =========================================================================

    [Test]
    public async Task PlantDetails_GetById_ActivePlant_VerifiesNamesNumericCoordsAnd8ByteRowVersionOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var (_, zoneId, rowId, _, _) = await GetHierarchyForPositionAsync(seeded.PositionId);
        var expectedDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var response = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var loc = root.GetProperty("location");
        var geoCoords = loc.GetProperty("location").GetProperty("coordinates");

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(Convert.FromBase64String(root.GetProperty("rowVersion").GetString()!), Has.Length.EqualTo(8));
            Assert.That(loc.GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(loc.GetProperty("positionCode").GetInt32(), Is.EqualTo(1));
            Assert.That(loc.GetProperty("rowId").GetGuid(), Is.EqualTo(rowId));
            Assert.That(loc.TryGetProperty("rowCode", out _), Is.False);
            Assert.That(loc.GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
            Assert.That(loc.GetProperty("zoneId").GetGuid(), Is.EqualTo(zoneId));
            Assert.That(loc.TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(loc.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(loc.GetProperty("location").GetProperty("type").GetString(), Is.EqualTo("Point"));
            Assert.That(geoCoords[0].GetDouble(), Is.EqualTo(106.15).Within(1e-9));
            Assert.That(geoCoords[1].GetDouble(), Is.EqualTo(10.15).Within(1e-9));
            Assert.That(root.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(root.TryGetProperty("varietyCode", out _), Is.False);
            Assert.That(root.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(root.GetProperty("plantingDate").GetString(), Is.EqualTo(expectedDate));
            Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("isEnded").GetBoolean(), Is.False);
            Assert.That(root.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(expectedDate));
            Assert.That(root.GetProperty("statusReason").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("notes").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("replacesPlantId").ValueKind, Is.EqualTo(JsonValueKind.Null));

            var statusHistory = root.GetProperty("statusHistory");
            Assert.That(statusHistory.GetArrayLength(), Is.EqualTo(1));
            Assert.That(statusHistory[0].GetProperty("status").GetString(), Is.EqualTo("Active"));
            Assert.That(statusHistory[0].GetProperty("effectiveDate").GetString(), Is.EqualTo(expectedDate));

            var positionHistory = root.GetProperty("positionHistory");
            Assert.That(positionHistory.GetArrayLength(), Is.EqualTo(1));
            Assert.That(positionHistory[0].GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(root.GetProperty("positionHistoryCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("linkedHistory").GetProperty("harvestHistoryAvailable").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task PlantDetails_GetById_EndedDeadPlant_VerifiesStatusHistoryEffectiveDatesOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var effectiveStr = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var plantingStr = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var getInit = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        using var initDoc = JsonDocument.Parse(await getInit.Content.ReadAsStringAsync());
        var rowVersion = initDoc.RootElement.GetProperty("rowVersion").GetString()!;

        using var changeResp = await ownerClient.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", new
        {
            newStatus = "Dead",
            effectiveDate = effectiveStr,
            reason = "Tree died after flooding.",
            rowVersion
        });
        Assert.That(changeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var detailResp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await detailResp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var hist = root.GetProperty("statusHistory");

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Dead"));
            Assert.That(root.GetProperty("isEnded").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(effectiveStr));
            Assert.That(root.GetProperty("statusReason").GetString(), Is.EqualTo("Tree died after flooding."));
            Assert.That(hist.GetArrayLength(), Is.EqualTo(2));
            Assert.That(hist[0].GetProperty("status").GetString(), Is.EqualTo("Dead"));
            Assert.That(hist[0].GetProperty("effectiveDate").GetString(), Is.EqualTo(effectiveStr));
            Assert.That(hist[1].GetProperty("status").GetString(), Is.EqualTo("Active"));
            Assert.That(hist[1].GetProperty("effectiveDate").GetString(), Is.EqualTo(plantingStr));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_ThreePlantReplacementChain_FollowsLocationAndQueriesOldPlantOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var variety2 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingStr = today.AddDays(-2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var ownerClient = CreateBearerClient(owner.Token);

        async Task<string> GetRvAsync(Guid id)
        {
            using var resp = await ownerClient.GetAsync($"/api/plants/{id}");
            using var d = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            return d.RootElement.GetProperty("rowVersion").GetString()!;
        }

        var rvA = await GetRvAsync(seededA.PlantId);
        using var repBResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = seededA.PlantId,
            varietyId = variety2,
            plantingDate = today.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = "Replace A with B.",
            rowVersion = rvA
        });
        Assert.That(repBResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var repBDoc = JsonDocument.Parse(await repBResp.Content.ReadAsStringAsync());
        var plantBId = repBDoc.RootElement.GetProperty("id").GetGuid();

        var rvB = await GetRvAsync(plantBId);
        using var repCResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = plantBId,
            varietyId = seededA.VarietyId,
            plantingDate = plantingStr,
            reason = "Replace B with C.",
            rowVersion = rvB
        });
        Assert.That(repCResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var locationC = repCResp.Headers.Location!.ToString();
        using var repCDoc = JsonDocument.Parse(await repCResp.Content.ReadAsStringAsync());
        var plantCId = repCDoc.RootElement.GetProperty("id").GetGuid();

        using var getCResp = await ownerClient.GetAsync(locationC);
        Assert.That(getCResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docC = JsonDocument.Parse(await getCResp.Content.ReadAsStringAsync());
        var posHistC = docC.RootElement.GetProperty("positionHistory").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(docC.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(plantCId));
            Assert.That(docC.RootElement.GetProperty("replacesPlantId").GetGuid(), Is.EqualTo(plantBId));
            Assert.That(docC.RootElement.GetProperty("positionHistoryCount").GetInt32(), Is.EqualTo(3));
            Guid[] expectedChainIds = [plantCId, plantBId, seededA.PlantId];
            Assert.That(posHistC.Select(x => x.GetProperty("plantId").GetGuid()).ToList(), Is.EqualTo(expectedChainIds));
            Assert.That(posHistC.Select(x => x.GetProperty("lifecycleStatus").GetString()).ToList(), Is.EqualTo(_replacementStatuses));
        });

        using var getAResp = await ownerClient.GetAsync($"/api/plants/{seededA.PlantId}");
        Assert.That(getAResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docA = JsonDocument.Parse(await getAResp.Content.ReadAsStringAsync());
        var posHistA = docA.RootElement.GetProperty("positionHistory").EnumerateArray().Select(x => x.GetProperty("plantId").GetGuid()).ToList();
        Guid[] expectedChainA = [plantCId, plantBId, seededA.PlantId];
        Assert.That(posHistA, Is.EqualTo(expectedChainA));
    }

    [Test]
    public async Task PlantDetails_GetById_LinkedHistory_DirectAndSpecificPlantsIncluded_RowExcludedOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var taskIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(
            _factory.Services,
            seeded,
            (CareTaskTargetScope.Plant, today.AddDays(1)),
            (CareTaskTargetScope.SpecificPlants, today.AddDays(2)),
            (CareTaskTargetScope.Row, today.AddDays(3)));

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");
        var returnedIds = lh.GetProperty("careTasks").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("careTaskCount").GetInt32(), Is.EqualTo(2));
            Guid[] expectedTaskIds = [taskIds[1], taskIds[0]];
            Assert.That(returnedIds, Is.EqualTo(expectedTaskIds));
            Assert.That(returnedIds, Does.Not.Contain(taskIds[2]));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_LinkedHistory_All5StatusesDeduplicatesOverlapExcludesRowZoneOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        var routineInputs = _allTaskStatuses
            .Select((_, idx) => (idx % 2 == 0 ? CareTaskTargetScope.Plant : CareTaskTargetScope.SpecificPlants, today.AddDays(idx + 1)))
            .Concat([(CareTaskTargetScope.Row, today.AddDays(10)), (CareTaskTargetScope.Zone, today.AddDays(11))])
            .ToArray();
        var routineIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded, routineInputs);
        var correctiveIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, _allTaskStatuses.Length);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ids = routineIds.Concat(correctiveIds).ToArray();
            var tasks = await db.CareTasks.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
            for (var i = 0; i < _allTaskStatuses.Length; i++)
            {
                db.Entry(tasks[routineIds[i]]).Property(t => t.Status).CurrentValue = _allTaskStatuses[i];
                db.Entry(tasks[correctiveIds[i]]).Property(t => t.Status).CurrentValue = _allTaskStatuses[i];
            }

            // OR overlap: retain CareTaskPlants junction while also setting TargetPlantId
            var overlap = tasks[routineIds[1]];
            db.Entry(overlap).Property(t => t.TargetScope).CurrentValue = CareTaskTargetScope.Plant;
            db.Entry(overlap).Property(t => t.TargetZoneId).CurrentValue = null;
            db.Entry(overlap).Property(t => t.TargetPlantId).CurrentValue = seeded.PlantId;
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");
        var expectedStatuses = _allTaskStatuses.Select(s => s.ToString()).Reverse().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("careTaskCount").GetInt32(), Is.EqualTo(5));
            Assert.That(lh.GetProperty("careTasks").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList(), Is.EqualTo(routineIds.Take(5).Reverse().ToList()));
            Assert.That(lh.GetProperty("careTasks").EnumerateArray().Select(t => t.GetProperty("status").GetString()).ToList(), Is.EqualTo(expectedStatuses));

            Assert.That(lh.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(5));
            Assert.That(lh.GetProperty("correctiveTasks").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList(), Is.EqualTo(correctiveIds.Reverse().ToList()));
            Assert.That(lh.GetProperty("correctiveTasks").EnumerateArray().Select(t => t.GetProperty("status").GetString()).ToList(), Is.EqualTo(expectedStatuses));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_CorrectiveOnly_SeparatesFromEmptyCareTasksWithFindingIdOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var correctiveTaskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("careTasks").GetArrayLength(), Is.Zero);
            Assert.That(lh.GetProperty("careTaskCount").GetInt32(), Is.Zero);
            Assert.That(lh.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(1));
            var cTask = lh.GetProperty("correctiveTasks")[0];
            Assert.That(cTask.GetProperty("id").GetGuid(), Is.EqualTo(correctiveTaskId));
            Assert.That(cTask.GetProperty("taskType").GetString(), Is.EqualTo("Corrective"));
            var findingId = lh.GetProperty("findings")[0].GetProperty("id").GetGuid();
            Assert.That(cTask.GetProperty("findingId").GetGuid(), Is.EqualTo(findingId));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_SameOwnerPeerPlant_IsolatesInspectionsAndFindingsOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var plantA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var posBId = await SeedEmptyPositionOnSameRowAsync(plantA.PositionId, 2);
        var today = PlantSpatialSeeder.VietnamToday();

        Guid peerPlantBId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plantB = Plant.Create(posBId, plantA.VarietyId, today.AddDays(-15), today).Value;
            db.Plants.Add(plantB);
            await db.SaveChangesAsync();
            peerPlantBId = plantB.Id;
        }

        var peerPlantB = plantA with { PositionId = posBId, PlantId = peerPlantBId, PlantingDate = today.AddDays(-15) };
        var inspAId = await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, plantA, today.AddDays(-2), InspectionScope.Plant);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, plantA, today.AddDays(-1), InspectionScope.Row);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, peerPlantB, today.AddDays(-1), InspectionScope.Plant);

        var findAId = await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, plantA, today.AddDays(-3), InspectionScope.Plant);
        await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, plantA, today.AddDays(-1), InspectionScope.Row);
        await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, peerPlantB, today.AddDays(-1), InspectionScope.Plant);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{plantA.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("inspectionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lh.GetProperty("inspections")[0].GetProperty("id").GetGuid(), Is.EqualTo(inspAId));
            Assert.That(lh.GetProperty("inspections")[0].GetProperty("notes").GetString(), Is.EqualTo("Leaves yellowing."));
            Assert.That(lh.GetProperty("findingCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lh.GetProperty("findings")[0].GetProperty("id").GetGuid(), Is.EqualTo(findAId));
            Assert.That(lh.GetProperty("findings")[0].GetProperty("description").GetString(), Is.EqualTo("Leaf spots observed."));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_ReplacedPlant_DoesNotInheritPredecessorLinkedHistoryOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seededA);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seededA, today);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var getAResp0 = await ownerClient.GetAsync($"/api/plants/{seededA.PlantId}");
        using var getADoc0 = JsonDocument.Parse(await getAResp0.Content.ReadAsStringAsync());
        var rvA = getADoc0.RootElement.GetProperty("rowVersion").GetString()!;

        using var unconfirmedResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = seededA.PlantId,
            varietyId = seededA.VarietyId,
            plantingDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = "Old tree replaced.",
            rowVersion = rvA
        });
        using var unconfirmedDoc = await AssertProblemDetailsAsync(unconfirmedResp, HttpStatusCode.Conflict, PlantErrors.OpenTasksNotConfirmedCode);
        var openTasksVersion = unconfirmedDoc.RootElement.GetProperty("openTasksVersion").GetString()!;

        using var repResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = seededA.PlantId,
            varietyId = seededA.VarietyId,
            plantingDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = "Old tree replaced.",
            confirmedOpenTasksVersion = openTasksVersion,
            rowVersion = rvA
        });
        Assert.That(repResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var repDoc = JsonDocument.Parse(await repResp.Content.ReadAsStringAsync());
        var plantBId = repDoc.RootElement.GetProperty("id").GetGuid();

        using var getBResp = await ownerClient.GetAsync($"/api/plants/{plantBId}");
        Assert.That(getBResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docB = JsonDocument.Parse(await getBResp.Content.ReadAsStringAsync());
        var lhB = docB.RootElement.GetProperty("linkedHistory");
        Assert.Multiple(() =>
        {
            Assert.That(lhB.GetProperty("correctiveTaskCount").GetInt32(), Is.Zero);
            Assert.That(lhB.GetProperty("inspectionCount").GetInt32(), Is.Zero);
            Assert.That(lhB.GetProperty("findingCount").GetInt32(), Is.Zero);
        });

        using var getAResp = await ownerClient.GetAsync($"/api/plants/{seededA.PlantId}");
        Assert.That(getAResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docA = JsonDocument.Parse(await getAResp.Content.ReadAsStringAsync());
        var lhA = docA.RootElement.GetProperty("linkedHistory");
        Assert.Multiple(() =>
        {
            Assert.That(lhA.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lhA.GetProperty("inspectionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lhA.GetProperty("findingCount").GetInt32(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task PlantDetails_InactiveOrchard_BothDetailAndPositionHistoryReturn200OverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var detailResp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var detailDoc = JsonDocument.Parse(await detailResp.Content.ReadAsStringAsync());
        Assert.That(detailDoc.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));

        using var histResp = await ownerClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        Assert.That(histResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var histDoc = JsonDocument.Parse(await histResp.Content.ReadAsStringAsync());
        Assert.That(histDoc.RootElement.GetProperty("plantCount").GetInt32(), Is.EqualTo(1));
        Assert.That(histDoc.RootElement.GetProperty("plants")[0].GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
    }

    [Test]
    public async Task PlantDetails_ReadOnlyIdempotent_Preserves8TablesAndExecutesZeroDml()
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

        using var d1 = await obsClient.GetAsync($"/api/plants/{seeded.PlantId}");
        using var d2 = await obsClient.GetAsync($"/api/plants/{seeded.PlantId}");
        using var h1 = await obsClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        using var h2 = await obsClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");

        Assert.That(d1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(d2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(h1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(h2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var bodyD1 = await d1.Content.ReadAsStringAsync();
        var bodyD2 = await d2.Content.ReadAsStringAsync();
        var bodyH1 = await h1.Content.ReadAsStringAsync();
        var bodyH2 = await h2.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(bodyD2, Is.EqualTo(bodyD1));
            Assert.That(bodyH2, Is.EqualTo(bodyH1));
            Assert.That(observer.DmlStatements, Is.Empty, "GET plant endpoints must execute zero INSERT/UPDATE/DELETE/MERGE commands.");
        });

        using (var scope = observedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var postSnapshot = await CaptureEightTablesSnapshotJsonAsync(db);
            Assert.That(postSnapshot, Is.EqualTo(preSnapshot));
        }
    }

    [Test]
    public async Task PlantDetails_GetById_TenancyIsolation_ForeignRandomAndOrchardlessOwnerReturn404PlantNotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var ownerNoOrchard = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB.UserId);

        using var clientA = CreateBearerClient(ownerA.Token);
        using var clientB = CreateBearerClient(ownerB.Token);
        using var clientNoOrchard = CreateBearerClient(ownerNoOrchard.Token);

        using var r1 = await clientB.GetAsync($"/api/plants/{seededA.PlantId}");
        await AssertProblemDetailsCodeAsync(r1, HttpStatusCode.NotFound, PlantErrors.NotFoundCode);

        using var r2 = await clientA.GetAsync($"/api/plants/{Guid.NewGuid()}");
        await AssertProblemDetailsCodeAsync(r2, HttpStatusCode.NotFound, PlantErrors.NotFoundCode);

        using var r3 = await clientNoOrchard.GetAsync($"/api/plants/{seededA.PlantId}");
        await AssertProblemDetailsCodeAsync(r3, HttpStatusCode.NotFound, PlantErrors.NotFoundCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.Id == seededA.PlantId), Is.True);
    }

    [Test]
    public async Task PlantDetails_GetPositionHistory_AllEnded_VerifiesLocationAndVarietyNamesOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var resp = await ownerClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var loc = root.GetProperty("location");
        var item = root.GetProperty("plants")[0];

        Assert.Multiple(() =>
        {
            Assert.That(loc.GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(loc.GetProperty("rowId").GetGuid(), Is.EqualTo(seeded.RowId));
            Assert.That(loc.GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
            Assert.That(loc.GetProperty("zoneId").GetGuid(), Is.EqualTo(seeded.ZoneId));
            Assert.That(loc.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(loc.TryGetProperty("rowCode", out _), Is.False);
            Assert.That(loc.TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(item.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(item.TryGetProperty("varietyCode", out _), Is.False);
            Assert.That(root.GetProperty("plantCount").GetInt32(), Is.EqualTo(1));
            Assert.That(item.GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(item.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Removed"));
            Assert.That(item.GetProperty("statusReason").GetString(), Is.EqualTo("Removed earlier."));
            Assert.That(item.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
        });
    }

    [Test]
    public async Task PlantDetails_GetPositionHistory_NeverPlanted_VerifiesLocationPositionIdOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var resp = await ownerClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("location").GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(root.GetProperty("plants").GetArrayLength(), Is.Zero);
            Assert.That(root.GetProperty("plantCount").GetInt32(), Is.Zero);
        });
    }

    [Test]
    public async Task PlantDetails_GetPositionHistory_TenancyIsolation_ForeignRandomAndOrchardlessOwnerReturn404PositionNotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var ownerNoOrchard = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB.UserId);

        using var clientA = CreateBearerClient(ownerA.Token);
        using var clientB = CreateBearerClient(ownerB.Token);
        using var clientNoOrchard = CreateBearerClient(ownerNoOrchard.Token);

        using var r1 = await clientB.GetAsync($"/api/plants/positions/{seededA.PositionId}/history");
        await AssertProblemDetailsCodeAsync(r1, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);

        using var r2 = await clientA.GetAsync($"/api/plants/positions/{Guid.NewGuid()}/history");
        await AssertProblemDetailsCodeAsync(r2, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);

        using var r3 = await clientNoOrchard.GetAsync($"/api/plants/positions/{seededA.PositionId}/history");
        await AssertProblemDetailsCodeAsync(r3, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);
    }

    [Test]
    public async Task PlantDetails_AuthGuards_Anonymous401_CoopRepAdminAndSyntheticNonOwner403OnBothEndpoints()
    {
        var coopUser = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var adminRoleUser = await _client.CreateAndLoginUserAsync(_factory, "Admin");
        var synthToken = CreateSyntheticPrincipalToken("SyntheticNonOwner");

        string[] endpoints = [$"/api/plants/{Guid.NewGuid()}", $"/api/plants/positions/{Guid.NewGuid()}/history"];
        string[] nonOwnerTokens = [coopUser.Token, adminRoleUser.Token, synthToken];
        foreach (var path in endpoints)
        {
            using var anonResp = await _client.GetAsync(path);
            await AssertProblemDetailsCodeAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

            foreach (var token in nonOwnerTokens)
            {
                using var roleClient = CreateBearerClient(token);
                using var resp = await roleClient.GetAsync(path);
                await AssertProblemDetailsCodeAsync(resp, HttpStatusCode.Forbidden, "Auth.Forbidden");
            }
        }
    }

    [Test]
    public async Task PlantDetails_EmptyGuidRouteParameters_AssertExactFieldAndCodeOnBothEndpoints()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var detailEmpty = await ownerClient.GetAsync($"/api/plants/{Guid.Empty}");
        await AssertValidationProblemAsync(detailEmpty, ("id", "Plant.Id.Required"));

        using var histEmpty = await ownerClient.GetAsync($"/api/plants/positions/{Guid.Empty}/history");
        await AssertValidationProblemAsync(histEmpty, ("positionId", "Plant.PlantPositionId.Required"));
    }

    [Test]
    public async Task PlantDetails_PersistenceSqlQueryBudget12And3_AndOpenApiSchemaAlignment()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var observer = new SqlBudgetObserver();
        using var observedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<IInterceptor>(observer);
            });
        });

        using (var scope = observedFactory.Services.CreateScope())
        {
            var queries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();

            observer.Reset();
            var detail = await queries.GetDetailAsync(owner.UserId, seeded.PlantId);
            Assert.That(detail, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(observer.Commands, Has.Count.EqualTo(12));
                Assert.That(observer.Commands[0], Does.Contain("OwnerId"));
                foreach (var cmd in observer.Commands)
                {
                    Assert.That(cmd, Does.Not.Contain("SELECT *"));
                }

                Assert.That(observer.TopBounds, Is.Not.Empty.And.All.EqualTo(50));
                Assert.That(observer.Commands.Count(c => c.Contains("COUNT(", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(5));
            });

            observer.Reset();
            var history = await queries.GetPositionHistoryAsync(owner.UserId, seeded.PositionId);
            Assert.That(history, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(observer.Commands, Has.Count.EqualTo(3));
                Assert.That(observer.Commands[0], Does.Contain("OwnerId"));
                foreach (var cmd in observer.Commands)
                {
                    Assert.That(cmd, Does.Not.Contain("SELECT *"));
                }

                Assert.That(observer.TopBounds, Is.EqualTo(_topBound50));
                Assert.That(observer.Commands[2], Does.Contain("COUNT("));
            });
        }

        using var openApiDoc = await FetchOpenApiDocumentAsync();
        var root = openApiDoc.RootElement;
        var paths = root.GetProperty("paths");

        var detailOp = paths.GetProperty("/api/plants/{id}").GetProperty("get");
        Assert.That(detailOp.GetProperty("operationId").GetString(), Is.EqualTo("Plants_GetById"));
        var detailResps = detailOp.GetProperty("responses");
        AssertOpenApiJsonResponse(detailResps, "200", nameof(PlantDetailResponse));
        foreach (var status in _openApiProblemStatuses404)
        {
            AssertOpenApiProblemJsonResponse(detailResps, status);
        }

        var histOp = paths.GetProperty("/api/plants/positions/{positionId}/history").GetProperty("get");
        Assert.That(histOp.GetProperty("operationId").GetString(), Is.EqualTo("Plants_GetPositionHistory"));
        var histResps = histOp.GetProperty("responses");
        AssertOpenApiJsonResponse(histResps, "200", nameof(PlantPositionHistoryResponse));
        foreach (var status in _openApiProblemStatuses404)
        {
            AssertOpenApiProblemJsonResponse(histResps, status);
        }

        AssertOpenApiSchemaHasProperties(root, nameof(PlantDetailResponse), _plantDetailExpectedProps);
        AssertOpenApiSchemaHasProperties(root, nameof(PlantPositionHistoryResponse), _plantPositionHistoryExpectedProps);
    }
}
