using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI2PositionsMapRegHistoryParityGapTests
{
    // =========================================================================
    // GROUP 3: Plant Registration (IT-PLG-001 .. IT-PLG-020)
    // =========================================================================

    [Test]
    public async Task RegisterPlants_SelectedPositions_OmittedAndExplicitActive_NoLocationHeaderExactSortingAuditAndOpenApi()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded1 = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var pos2 = await SeedEmptyPositionOnSameRowAsync(seeded1.PositionId, 2);

        Guid row2Pos1, row2Pos2;
        Guid orchardId = seeded1.OrchardId;
        Guid varietyId = seeded1.VarietyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var posEntity = await db.PlantPositions.Include(p => p.PlantingRow!).SingleAsync(p => p.Id == seeded1.PositionId);
            var row2 = PlantingRow.Create(posEntity.PlantingRow!.ZoneId, "Row 2", CreateLineString(106.12, 10.14, 106.28, 10.24));
            db.PlantingRows.Add(row2);
#if !NAME_KEY_DROP
            db.Entry(row2).Property<string>("RowCode").CurrentValue = "ROW-02";
#endif
            var pA = PlantPosition.Create(row2.Id, 1, CreatePoint(106.14, 10.16));
            var pB = PlantPosition.Create(row2.Id, 2, CreatePoint(106.16, 10.17));
            await db.PlantPositions.AddRangeAsync(pA, pB);
            await db.SaveChangesAsync();
            row2Pos1 = pA.Id;
            row2Pos2 = pB.Id;
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 1. Omitted initialStatus on single position
        using var singleResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded1.PositionId],
            varietyId,
            plantingDate = todayStr
        });
        Assert.That(singleResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(singleResp.Headers.Location, Is.Null);
        var singleDto = await singleResp.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        Assert.That(singleDto!.RegisteredCount, Is.EqualTo(1));
        Assert.That(singleDto.SkippedOccupiedCount, Is.Zero);

        // 2. Multi-row explicit Active + statusEffectiveDate == plantingDate + padded notes
        Guid[] multiInputIds = [row2Pos2, pos2, row2Pos1];
        using var multiResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = multiInputIds,
            varietyId,
            plantingDate = todayStr,
            initialStatus = "Active",
            statusEffectiveDate = todayStr,
            notes = "  Multi-row note.  "
        });
        Assert.That(multiResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(multiResp.Headers.Location, Is.Null);
        var multiDto = await multiResp.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        var expectedSortedIds = multiInputIds.OrderBy(id => id).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(multiDto!.RegisteredCount, Is.EqualTo(3));
            Assert.That(multiDto.SkippedOccupiedCount, Is.Zero);
            Assert.That(multiDto.RegisteredPositionIds, Is.EqualTo(expectedSortedIds));
            Assert.That(multiDto.RegisteredPlantIds, Has.Count.EqualTo(3));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 3; i++)
            {
                var pId = multiDto!.RegisteredPlantIds[i];
                var posId = multiDto.RegisteredPositionIds[i];
                var dbPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == pId);
                var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == pId);
                Assert.Multiple(() =>
                {
                    Assert.That(dbPlant.PlantPositionId, Is.EqualTo(posId));
                    Assert.That(dbPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
                    Assert.That(dbPlant.Notes, Is.EqualTo("Multi-row note."));
                    Assert.That(dbPlant.ReplacesPlantId, Is.Null);
                    Assert.That(history.Action, Is.EqualTo("Create"));
                    Assert.That(history.OldValues, Is.Null);
                    Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
                    Assert.That(history.ClientIp, Is.Null);
                });

                using var newDoc = JsonDocument.Parse(history.NewValues!);
                var root = newDoc.RootElement;
                Assert.That(root.GetProperty("plantPositionId").GetGuid(), Is.EqualTo(posId));
                Assert.That(root.GetProperty("varietyId").GetGuid(), Is.EqualTo(varietyId));
                Assert.That(root.GetProperty("plantingDate").GetString(), Is.EqualTo(todayStr));
                Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
                Assert.That(root.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(todayStr));
                Assert.That(root.GetProperty("statusReason").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(root.GetProperty("notes").GetString(), Is.EqualTo("Multi-row note."));
            }
        }

        // OpenAPI contract verification
        using var openApiDoc = await FetchOpenApiDocumentAsync();
        var regOp = openApiDoc.RootElement.GetProperty("paths")
            .GetProperty("/api/orchards/{orchardId}/plants/registrations")
            .GetProperty("post");
        Assert.That(regOp.GetProperty("operationId").GetString(), Is.EqualTo("Plants_RegisterPlants"));
        var responses = regOp.GetProperty("responses");
        AssertOpenApiJsonResponse(responses, "201", nameof(RegisterPlantsResponse));
        foreach (var status in _openApiProblemStatusesAll)
        {
            AssertOpenApiProblemJsonResponse(responses, status);
        }

        AssertOpenApiSchemaHasProperties(openApiDoc.RootElement, nameof(RegisterPlantsResponse), _registerPlantsExpectedProps);
    }

    [Test]
    public async Task RegisterPlants_NonActiveHistoricalStatuses_DeadRemovedEnded_PersistTrimmedAndAudits()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId, extraPositionsCount: 2);

        List<Guid> allPosIds;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowId = await db.PlantPositions.Where(p => p.Id == seeded.PositionId).Select(p => p.PlantingRowId).SingleAsync();
            allPosIds = await db.PlantPositions.Where(p => p.PlantingRowId == rowId).OrderBy(p => p.PositionCode).Select(p => p.Id).ToListAsync();
        }

        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-20);
        (Guid PosId, PlantLifecycleStatus Status, DateOnly EffectiveDate, string Reason, string Notes)[] scenarios =
        [
            (PosId: allPosIds[0], Status: PlantLifecycleStatus.Dead, EffectiveDate: plantingDate, Reason: "  Nursery frost damage  ", Notes: "  Note dead  "),
            (PosId: allPosIds[1], Status: PlantLifecycleStatus.Removed, EffectiveDate: today.AddDays(-5), Reason: "  Row thinned  ", Notes: "  Note removed  "),
            (PosId: allPosIds[2], Status: PlantLifecycleStatus.Ended, EffectiveDate: today.AddDays(-1), Reason: "  Cycle finished  ", Notes: "  Note ended  ")
        ];

        using var ownerClient = CreateBearerClient(owner.Token);
        foreach (var item in scenarios)
        {
            using var resp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[item.PosId],
                varietyId = seeded.VarietyId,
                plantingDate = plantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                initialStatus = item.Status.ToString(),
                statusEffectiveDate = item.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                statusReason = item.Reason,
                notes = item.Notes
            });
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            var dto = await resp.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
            var plantId = dto!.RegisteredPlantIds.Single();

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == plantId);
            var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == plantId);
            Assert.Multiple(() =>
            {
                Assert.That(dbPlant.LifecycleStatus, Is.EqualTo(item.Status));
                Assert.That(dbPlant.IsTerminal, Is.True);
                Assert.That(dbPlant.StatusEffectiveDate, Is.EqualTo(item.EffectiveDate));
                Assert.That(dbPlant.StatusReason, Is.EqualTo(item.Reason.Trim()));
                Assert.That(dbPlant.Notes, Is.EqualTo(item.Notes.Trim()));
                Assert.That(audit.Action, Is.EqualTo("Create"));
                Assert.That(audit.Reason, Is.EqualTo(item.Reason.Trim()));
            });
        }
    }

    [Test]
    public async Task RegisterPlants_AllEmptyInRow_Registers2EmptyAndLeavesActivePlantUntouched()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var empty1 = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 2);
        var empty2 = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 3);
        var (_, zoneId, rowId, _, _) = await GetHierarchyForPositionAsync(seeded.PositionId);

        byte[] activeRowVersionBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            activeRowVersionBefore = await db.Plants.AsNoTracking().Where(p => p.Id == seeded.PlantId).Select(p => p.RowVersion).SingleAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await resp.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        Guid[] emptyIds = [empty1, empty2];
        var expectedSorted = emptyIds.OrderBy(id => id).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(dto!.RegisteredCount, Is.EqualTo(2));
            Assert.That(dto.RegisteredPositionIds, Is.EqualTo(expectedSorted));
            Assert.That(dto.SkippedOccupiedCount, Is.Zero);
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Empty);
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var activeAfter = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(activeAfter.RowVersion, Is.EqualTo(activeRowVersionBefore));
            Assert.That(activeAfter.PlantPositionId, Is.EqualTo(seeded.PositionId));

            var createdPlants = await db.Plants.AsNoTracking().Where(p => dto!.RegisteredPlantIds.Contains(p.Id)).ToListAsync();
            var createdAudits = await db.ChangeHistories.AsNoTracking().Where(h => dto!.RegisteredPlantIds.Contains(h.EntityId)).ToListAsync();
            Assert.That(createdPlants, Has.Count.EqualTo(2));
            Assert.That(createdAudits, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task RegisterPlants_MixedOccupancyTwoStep_409TokenWith0Writes_Then201Confirmed()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPos = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 2);
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        int plantsBefore;
        int auditsBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            plantsBefore = await db.Plants.AsNoTracking().CountAsync();
            auditsBefore = await db.ChangeHistories.AsNoTracking().CountAsync();
        }

        using var step1 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId, emptyPos],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = false
        });
        using var doc1 = await AssertProblemDetailsAsync(step1, HttpStatusCode.Conflict, "Plant.OccupiedPositionsConfirmationRequired");
        var root1 = doc1.RootElement;
        var token = root1.GetProperty("confirmationSnapshotToken").GetString()!;
        Assert.Multiple(() =>
        {
            Assert.That(root1.GetProperty("occupiedCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root1.GetProperty("remainingEmptyCount").GetInt32(), Is.EqualTo(1));
            Guid[] expectedOccupied = [seeded.PositionId];
            Assert.That(root1.GetProperty("occupiedPositionIds").EnumerateArray().Select(e => e.GetGuid()).ToList(), Is.EqualTo(expectedOccupied));
            Assert.That(token, Has.Length.EqualTo(43));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().CountAsync(), Is.EqualTo(plantsBefore));
            Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(), Is.EqualTo(auditsBefore));
        }

        using var step2 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId, emptyPos],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = true,
            confirmationSnapshotToken = token
        });
        Assert.That(step2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto2 = await step2.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto2!.RegisteredCount, Is.EqualTo(1));
            Assert.That(dto2.SkippedOccupiedCount, Is.EqualTo(1));
            Guid[] expectedRegistered = [emptyPos];
            Guid[] expectedSkipped = [seeded.PositionId];
            Assert.That(dto2.RegisteredPositionIds, Is.EqualTo(expectedRegistered));
            Assert.That(dto2.SkippedOccupiedPositionIds, Is.EqualTo(expectedSkipped));
        });
    }

    [Test]
    public async Task RegisterPlants_AuthGuards_Anonymous401_CoopRepAndTemporaryWorker403Forbidden()
    {
        var coop = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var worker = await _client.CreateAndLoginUserAsync(_factory, "TemporaryWorker");
        var url = $"/api/orchards/{Guid.NewGuid()}/plants/registrations";
        var payload = new { mode = "SelectedPositions", positionIds = (Guid[])[Guid.NewGuid()], varietyId = Guid.NewGuid(), plantingDate = PlantSpatialSeeder.VietnamToday() };

        using var anonResp = await _client.PostAsJsonAsync(url, payload);
        await AssertProblemDetailsCodeAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        string[] roleTokens = [coop.Token, worker.Token];
        foreach (var token in roleTokens)
        {
            using var nonOwnerClient = CreateBearerClient(token);
            using var resp = await nonOwnerClient.PostAsJsonAsync(url, payload);
            await AssertProblemDetailsCodeAsync(resp, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }
    }

    [Test]
    public async Task RegisterPlants_CrossOwnerAndMissingHierarchy_Return404WithoutHydratingRow()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await SeedEmptyHierarchyForPlantAsync(ownerA.UserId);
        var seededB = await SeedEmptyHierarchyForPlantAsync(ownerB.UserId);
        var (_, zoneA, rowA, _, _) = await GetHierarchyForPositionAsync(seededA.PositionId);
        var (_, _, rowB, _, _) = await GetHierarchyForPositionAsync(seededB.PositionId);
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var clientA = CreateBearerClient(ownerA.Token);
        using var clientB = CreateBearerClient(ownerB.Token);

        // Owner B targeting Owner A orchard
        using var foreignOrchardResp = await clientB.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seededB.PositionId],
            varietyId = seededB.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(foreignOrchardResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        // Missing orchard
        using var missingOrchardResp = await clientA.PostAsJsonAsync($"/api/orchards/{Guid.NewGuid()}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seededA.PositionId],
            varietyId = seededA.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(missingOrchardResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        // Foreign & missing PositionIds in SelectedPositions
        Guid[] badPositionIds = [seededB.PositionId, Guid.NewGuid()];
        foreach (var badPos in badPositionIds)
        {
            using var badPosResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[badPos],
                varietyId = seededA.VarietyId,
                plantingDate = todayStr
            });
            await AssertProblemDetailsCodeAsync(badPosResp, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);
        }

        // Missing ZoneId or foreign RowId in AllEmptyInRow -> always PlantingRow.NotFound
        using var missingZoneResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = Guid.NewGuid(),
            rowId = rowA,
            varietyId = seededA.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(missingZoneResp, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        using var foreignRowResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = zoneA,
            rowId = rowB,
            varietyId = seededA.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(foreignRowResp, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        // Missing Variety
        using var missingVarietyResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seededA.PositionId],
            varietyId = Guid.NewGuid(),
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(missingVarietyResp, HttpStatusCode.NotFound, VarietyErrors.NotFoundCode);
    }

    [Test]
    public async Task RegisterPlants_InactiveOrchardAndInactiveVariety_Return409WithZeroWrites()
    {
        var owner1 = await _client.CreateAndLoginUserAsync(_factory);
        var inactiveOrchardPlant = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner1.UserId);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbOrchard = await db.MemberOrchards.SingleAsync(o => o.Id == inactiveOrchardPlant.OrchardId);
            dbOrchard.Deactivate("Inactive test orchard.");
            await db.SaveChangesAsync();
        }

        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client1 = CreateBearerClient(owner1.Token);
        using var respOrchard = await client1.PostAsJsonAsync($"/api/orchards/{inactiveOrchardPlant.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[inactiveOrchardPlant.PositionId],
            varietyId = inactiveOrchardPlant.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(respOrchard, HttpStatusCode.Conflict, MemberOrchardErrors.OrchardInactive.Code);

        var owner2 = await _client.CreateAndLoginUserAsync(_factory);
        var activeOrchard = await SeedEmptyHierarchyForPlantAsync(owner2.UserId);
        var retiredVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services, retired: true);

        using var client2 = CreateBearerClient(owner2.Token);
        using var respVariety = await client2.PostAsJsonAsync($"/api/orchards/{activeOrchard.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[activeOrchard.PositionId],
            varietyId = retiredVarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(respVariety, HttpStatusCode.Conflict, "Variety.Inactive");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == inactiveOrchardPlant.PositionId || p.PlantPositionId == activeOrchard.PositionId), Is.False);
    }

    [Test]
    public async Task RegisterPlants_SelectedPositions_HistoricalConflictAndAllOccupied_Return409WithZeroWrites()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seededActive = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPos = await SeedEmptyPositionOnSameRowAsync(seededActive.PositionId, 2);
        var historicalPos = await SeedEmptyPositionOnSameRowAsync(seededActive.PositionId, 3);
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ended = Plant.CreateHistorical(historicalPos, seededActive.VarietyId, today.AddDays(-10), PlantLifecycleStatus.Ended, today.AddDays(-2), today, "Ended tree.").Value;
            db.Plants.Add(ended);
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);

        // Policy 2A historical conflict
        using var histResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seededActive.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[emptyPos, historicalPos],
            varietyId = seededActive.VarietyId,
            plantingDate = todayStr
        });
        using var histDoc = await AssertProblemDetailsAsync(histResp, HttpStatusCode.Conflict, "Plant.PositionRequiresReplacement");
        var reqReplaceIds = histDoc.RootElement.GetProperty("requiresReplacementPositionIds").EnumerateArray().Select(x => x.GetGuid()).ToList();
        Guid[] expectedReplaceIds = [historicalPos];
        Assert.That(reqReplaceIds, Is.EqualTo(expectedReplaceIds));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == emptyPos), Is.False);
        }

        // All positions occupied (confirmRemaining false and true)
        foreach (var confirm in _falseTrueValues)
        {
            using var occResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seededActive.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seededActive.PositionId],
                varietyId = seededActive.VarietyId,
                plantingDate = todayStr,
                confirmRemaining = confirm,
                confirmationSnapshotToken = confirm ? new string('A', 43) : null
            });
            using var occDoc = await AssertProblemDetailsAsync(occResp, HttpStatusCode.Conflict, "Plant.AllPositionsOccupied");
            Assert.That(occDoc.RootElement.GetProperty("occupiedCount").GetInt32(), Is.EqualTo(1));
            Guid[] expectedOccupiedIds = [seededActive.PositionId];
            Assert.That(occDoc.RootElement.GetProperty("occupiedPositionIds").EnumerateArray().Select(e => e.GetGuid()).ToList(), Is.EqualTo(expectedOccupiedIds));
        }
    }

    [Test]
    public async Task RegisterPlants_StaleConfirmationSnapshotToken_FabricatedMutationAndPayloadDrift_Return409SnapshotMismatch()
    {
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Variant 1: Fabricated 43-char token
        var owner1 = await _client.CreateAndLoginUserAsync(_factory);
        var s1 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner1.UserId);
        var e1 = await SeedEmptyPositionOnSameRowAsync(s1.PositionId, 2);
        using var c1 = CreateBearerClient(owner1.Token);
        using var v1Resp = await c1.PostAsJsonAsync($"/api/orchards/{s1.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s1.PositionId, e1],
            varietyId = s1.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = true,
            confirmationSnapshotToken = "stale_snapshot_token_valid_43_chars_abcdef1"
        });
        using var v1Doc = await AssertProblemDetailsAsync(v1Resp, HttpStatusCode.Conflict, "Plant.StaleConfirmationSnapshot");
        Assert.That(v1Doc.RootElement.GetProperty("staleSnapshotReason").GetString(), Is.EqualTo("SnapshotMismatch"));

        // Variant 2: Intervening DB mutation between step 1 and step 2
        var owner2 = await _client.CreateAndLoginUserAsync(_factory);
        var s2 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner2.UserId);
        var e2a = await SeedEmptyPositionOnSameRowAsync(s2.PositionId, 2);
        var e2b = await SeedEmptyPositionOnSameRowAsync(s2.PositionId, 3);
        using var c2 = CreateBearerClient(owner2.Token);

        using var s2Step1 = await c2.PostAsJsonAsync($"/api/orchards/{s2.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s2.PositionId, e2a, e2b],
            varietyId = s2.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = false
        });
        using var s2Doc1 = await AssertProblemDetailsAsync(s2Step1, HttpStatusCode.Conflict, "Plant.OccupiedPositionsConfirmationRequired");
        var tok2 = s2Doc1.RootElement.GetProperty("confirmationSnapshotToken").GetString()!;

        using var intervening = await c2.PostAsJsonAsync($"/api/orchards/{s2.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[e2a],
            varietyId = s2.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(intervening.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var v2Resp = await c2.PostAsJsonAsync($"/api/orchards/{s2.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s2.PositionId, e2a, e2b],
            varietyId = s2.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = true,
            confirmationSnapshotToken = tok2
        });
        using var v2Doc = await AssertProblemDetailsAsync(v2Resp, HttpStatusCode.Conflict, "Plant.StaleConfirmationSnapshot");
        Assert.That(v2Doc.RootElement.GetProperty("staleSnapshotReason").GetString(), Is.EqualTo("SnapshotMismatch"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == e2b), Is.False);
        }

        // Variant 3: Payload-change-only (notes changed)
        var owner3 = await _client.CreateAndLoginUserAsync(_factory);
        var s3 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner3.UserId);
        var e3 = await SeedEmptyPositionOnSameRowAsync(s3.PositionId, 2);
        using var c3 = CreateBearerClient(owner3.Token);

        using var s3Step1 = await c3.PostAsJsonAsync($"/api/orchards/{s3.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s3.PositionId, e3],
            varietyId = s3.VarietyId,
            plantingDate = todayStr,
            notes = "Initial notes",
            confirmRemaining = false
        });
        using var s3Doc1 = await AssertProblemDetailsAsync(s3Step1, HttpStatusCode.Conflict, "Plant.OccupiedPositionsConfirmationRequired");
        var tok3 = s3Doc1.RootElement.GetProperty("confirmationSnapshotToken").GetString()!;

        using var v3Resp = await c3.PostAsJsonAsync($"/api/orchards/{s3.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s3.PositionId, e3],
            varietyId = s3.VarietyId,
            plantingDate = todayStr,
            notes = "Altered notes",
            confirmRemaining = true,
            confirmationSnapshotToken = tok3
        });
        using var v3Doc = await AssertProblemDetailsAsync(v3Resp, HttpStatusCode.Conflict, "Plant.StaleConfirmationSnapshot");
        Assert.That(v3Doc.RootElement.GetProperty("staleSnapshotReason").GetString(), Is.EqualTo("SnapshotMismatch"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == e1 || p.PlantPositionId == e3), Is.False);
        }
    }

    [Test]
    public async Task RegisterPlants_SerializationOmittedModeBadEnumEmptyGuidNonGuidAnd415_FailBeforeHandler()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var malformed = await SendRawJsonAsync(_client, HttpMethod.Post, url, "{bad", "application/json", owner.Token);
        await AssertValidationProblemAsync(malformed, (null, "Common.InvalidJsonFormat"));

        using var emptyBody = await SendRawJsonAsync(_client, HttpMethod.Post, url, "", "application/json", owner.Token);
        await AssertValidationProblemAsync(emptyBody, (null, "Common.InvalidInput"));

        using var nullBody = await SendRawJsonAsync(_client, HttpMethod.Post, url, "null", "application/json", owner.Token);
        await AssertValidationProblemAsync(nullBody, (null, "Common.InvalidInput"));

        var omittedModeJson = $$$"""{"positionIds":["{{{seeded.PositionId}}}"],"varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}"}""";
        using var omittedMode = await SendRawJsonAsync(_client, HttpMethod.Post, url, omittedModeJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(omittedMode, ("mode", "Plant.Mode.Required"));

        var badEnumJson = $$$"""{"mode":"BadEnum","positionIds":["{{{seeded.PositionId}}}"],"varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}"}""";
        using var badEnum = await SendRawJsonAsync(_client, HttpMethod.Post, url, badEnumJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(badEnum, ("mode", "Common.InvalidInputType"));

        var wrongPosTypeJson = $$$"""{"mode":"SelectedPositions","positionIds":"not-array","varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}"}""";
        using var wrongPosType = await SendRawJsonAsync(_client, HttpMethod.Post, url, wrongPosTypeJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(wrongPosType, ("positionIds", "Common.InvalidInputType"));

        var wrongBoolJson = $$$"""{"mode":"SelectedPositions","positionIds":["{{{seeded.PositionId}}}"],"varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}","confirmRemaining":"yes"}""";
        using var wrongBool = await SendRawJsonAsync(_client, HttpMethod.Post, url, wrongBoolJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(wrongBool, ("confirmRemaining", "Common.InvalidInputType"));

        using var ownerClient = CreateBearerClient(owner.Token);
        using var emptyGuidRoute = await ownerClient.PostAsJsonAsync($"/api/orchards/{Guid.Empty}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(emptyGuidRoute, ("orchardId", "Plant.OrchardId.Required"));

        using var nonGuidRoute = await ownerClient.PostAsJsonAsync("/api/orchards/not-a-guid/plants/registrations", new { mode = "SelectedPositions" });
        await AssertProblemDetailsCodeAsync(nonGuidRoute, HttpStatusCode.NotFound, "Common.EndpointNotFound");

        using var textPlain = await SendRawJsonAsync(_client, HttpMethod.Post, url, "{}", "text/plain", owner.Token);
        await AssertProblemDetailsCodeAsync(textPlain, HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
    }

    [Test]
    public async Task RegisterPlants_SelectedPositions_ValidationErrors_EmptyNullDuplicateEmptyGuidAndZoneRowNotAllowed()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var emptyArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(emptyArr, ("positionIds", "Plant.PositionIds.Empty"));

        using var nullArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[]?)null,
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(nullArr,
            ("positionIds", "Plant.PositionIds.Required"),
            ("positionIds", "Plant.PositionIds.Empty"));

        var dupGuid = seeded.PositionId;
        using var dupArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[dupGuid, dupGuid],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(dupArr, ("positionIds", "Plant.PositionIds.Duplicate"));

        using var emptyElemArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[Guid.Empty],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(emptyElemArr, ("positionIds", "Plant.PositionIds.InvalidElement"));

        using var zoneRowDisallowed = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            zoneId = Guid.NewGuid(),
            rowId = Guid.NewGuid(),
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(zoneRowDisallowed,
            ("zoneId", "Plant.ZoneId.NotAllowed"),
            ("rowId", "Plant.RowId.NotAllowed"));
    }

    [Test]
    public async Task RegisterPlants_SelectedPositions_BatchBounds_1And500Succeed201_501FailsOutOfRange()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded1 = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var owner500 = await _client.CreateAndLoginUserAsync(_factory);
        var seeded500 = await SeedEmptyHierarchyForPlantAsync(owner500.UserId, extraPositionsCount: 499);
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);
        using var ownerClient500 = CreateBearerClient(owner500.Token);

        // Count = 1
        using var resp1 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded1.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded1.PositionId],
            varietyId = seeded1.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto1 = await resp1.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        Assert.That(dto1!.RegisteredCount, Is.EqualTo(1));
        Assert.That(dto1.SkippedOccupiedCount, Is.Zero);

        // Count = 500
        List<Guid> ids500;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowId = await db.PlantPositions.Where(p => p.Id == seeded500.PositionId).Select(p => p.PlantingRowId).SingleAsync();
            ids500 = await db.PlantPositions.Where(p => p.PlantingRowId == rowId).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
        }

        Assert.That(ids500, Has.Count.EqualTo(500));
        var expectedSortedIds500 = ids500.OrderBy(id => id).ToList();
        using var resp500 = await ownerClient500.PostAsJsonAsync($"/api/orchards/{seeded500.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = ids500,
            varietyId = seeded500.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(resp500.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto500 = await resp500.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto500!.RegisteredCount, Is.EqualTo(500));
            Assert.That(dto500.SkippedOccupiedCount, Is.Zero);
            Assert.That(dto500.RegisteredPositionIds, Is.EqualTo(expectedSortedIds500));
            Assert.That(dto500.RegisteredPlantIds, Has.Count.EqualTo(500));
        });

        // Count = 501
        using var resp501 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded1.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray(),
            varietyId = seeded1.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(resp501, ("positionIds", "Plant.PositionIds.OutOfRange"));
    }

    [Test]
    public async Task RegisterPlants_AllEmptyInRow_EmptyRow400_500Success201_501CountAnd501Drift400BatchSizeExceeded()
    {
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 1. 0 positions on row -> 400 Plant.RowHasNoPositions
        var (token0, orchard0, zone0, emptyZeroRow, _) = await SetupPositionHierarchyAsync();
        using var client0 = CreateBearerClient(token0);
        var variety0 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        using var zeroResp = await client0.PostAsJsonAsync($"/api/orchards/{orchard0.Id}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = zone0.Id,
            rowId = emptyZeroRow.Id,
            varietyId = variety0,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(zeroResp, HttpStatusCode.BadRequest, "Plant.RowHasNoPositions");

        // 2. 500 empty positions -> 201 Created
        var owner500 = await _client.CreateAndLoginUserAsync(_factory);
        var seeded500 = await SeedEmptyHierarchyForPlantAsync(owner500.UserId, extraPositionsCount: 499);
        var (_, zone500, row500, _, _) = await GetHierarchyForPositionAsync(seeded500.PositionId);
        using var client500 = CreateBearerClient(owner500.Token);
        using var success500 = await client500.PostAsJsonAsync($"/api/orchards/{seeded500.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = zone500,
            rowId = row500,
            varietyId = seeded500.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(success500.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto500 = await success500.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        Assert.That(dto500!.RegisteredCount, Is.EqualTo(500));

        // 3. 501 scalar count AND 500 scalar + 501 projection drift -> 400 Plant.BatchSizeExceeded
        var ownerDrift = await _client.CreateAndLoginUserAsync(_factory);
        var seededDrift = await SeedEmptyHierarchyForPlantAsync(ownerDrift.UserId);
        var (_, zoneD, rowD, _, _) = await GetHierarchyForPositionAsync(seededDrift.PositionId);

        foreach (var useDrift in _falseTrueValues)
        {
            using var driftFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IPlantQueries>();
                    services.AddScoped<IPlantQueries>(sp =>
                    {
                        var inner = new PlantRepository(sp.GetRequiredService<ApplicationDbContext>());
                        return new OverflowOrDriftPlantQueries(
                            inner,
                            simulatedScalarCount: useDrift ? 500 : 501,
                            simulateProjectionOverflow: useDrift);
                    });
                });
            });

            using var driftClient = CreateBearerClient(ownerDrift.Token, driftFactory);
            using var overflowResp = await driftClient.PostAsJsonAsync($"/api/orchards/{seededDrift.OrchardId}/plants/registrations", new
            {
                mode = "AllEmptyInRow",
                zoneId = zoneD,
                rowId = rowD,
                varietyId = seededDrift.VarietyId,
                plantingDate = todayStr
            });
            await AssertProblemDetailsCodeAsync(overflowResp, HttpStatusCode.BadRequest, "Plant.BatchSizeExceeded");
        }
    }

    [Test]
    public async Task RegisterPlants_AllEmptyInRowExclusivityAndStrictNullConfirmationTokenValidation()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var (_, zoneId, rowId, _, _) = await GetHierarchyForPositionAsync(seeded.PositionId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var missingZoneRow = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "AllEmptyInRow",
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(missingZoneRow,
            ("zoneId", "Plant.ZoneId.Required"),
            ("rowId", "Plant.RowId.Required"));

        using var disallowedPosConfirm = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(disallowedPosConfirm,
            ("positionIds", "Plant.PositionIds.NotAllowed"),
            ("confirmRemaining", "Plant.Confirmation.NotAllowedForEmptyMode"));

        foreach (var tok in _forbiddenTokenVariants)
        {
            using var tokAllEmpty = await ownerClient.PostAsJsonAsync(url, new
            {
                mode = "AllEmptyInRow",
                zoneId,
                rowId,
                confirmationSnapshotToken = tok,
                varietyId = seeded.VarietyId,
                plantingDate = todayStr
            });
            await AssertValidationProblemAsync(tokAllEmpty, ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.NotAllowed"));

            using var tokUnconfirmed = await ownerClient.PostAsJsonAsync(url, new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seeded.PositionId],
                confirmRemaining = false,
                confirmationSnapshotToken = tok,
                varietyId = seeded.VarietyId,
                plantingDate = todayStr
            });
            await AssertValidationProblemAsync(tokUnconfirmed, ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.NotAllowed"));
        }

        // SelectedPositions + confirmRemaining=true
        using var nullTok = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            confirmationSnapshotToken = (string?)null,
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        using (var nullDoc = await AssertProblemDetailsAsync(nullTok, HttpStatusCode.BadRequest, "Common.ValidationFailed"))
        {
            var codes = ReadValidationCodes(nullDoc);
            Assert.That(codes, Is.EqualTo(_tokenRequiredCodeOnly));
        }

        using var wsTok = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            confirmationSnapshotToken = "   ",
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(wsTok,
            ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.Required"),
            ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.Invalid"));

        using var badTok = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            confirmationSnapshotToken = "bad",
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(badTok, ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.Invalid"));
    }

    [Test]
    public async Task RegisterPlants_DateAndReasonValidationErrors_ReturnExactFieldCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var pastStr = today.AddDays(-10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var earlierStr = today.AddDays(-11).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var futureStr = today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var missingDate = await ownerClient.PostAsJsonAsync(url, new { mode = "SelectedPositions", positionIds = (Guid[])[seeded.PositionId], varietyId = seeded.VarietyId });
        await AssertValidationProblemAsync(missingDate, ("plantingDate", "Plant.PlantingDate.Required"));

        using var futureDate = await ownerClient.PostAsJsonAsync(url, new { mode = "SelectedPositions", positionIds = (Guid[])[seeded.PositionId], varietyId = seeded.VarietyId, plantingDate = futureStr });
        await AssertValidationProblemAsync(futureDate, ("plantingDate", "Plant.PlantingDate.InFuture"));

        using var activeMismatch = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Active",
            statusEffectiveDate = todayStr,
            statusReason = "Disallowed reason"
        });
        await AssertValidationProblemAsync(activeMismatch,
            ("statusEffectiveDate", "Plant.StatusEffectiveDate.MismatchWithPlantingDate"),
            ("statusReason", "Plant.StatusReason.NotAllowed"));

        using var deadMissingEffAndReason = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Dead",
            statusReason = "   "
        });
        await AssertValidationProblemAsync(deadMissingEffAndReason,
            ("statusEffectiveDate", "Plant.StatusEffectiveDate.Required"),
            ("statusReason", "Plant.StatusReason.Required"));

        using var deadBeforePlanting = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Dead",
            statusEffectiveDate = earlierStr,
            statusReason = "Dead early"
        });
        await AssertValidationProblemAsync(deadBeforePlanting, ("statusEffectiveDate", "Plant.StatusEffectiveDate.BeforePlantingDate"));

        using var deadFuture = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Dead",
            statusEffectiveDate = futureStr,
            statusReason = "Dead future"
        });
        await AssertValidationProblemAsync(deadFuture, ("statusEffectiveDate", "Plant.StatusEffectiveDate.InFuture"));
    }

    [Test]
    public async Task RegisterPlants_StringBounds500And501WithPadding_WhitespaceNotesNormalizationAndTodayBoundary()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId, extraPositionsCount: 2);
        List<Guid> positions;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowId = await db.PlantPositions.Where(p => p.Id == seeded.PositionId).Select(p => p.PlantingRowId).SingleAsync();
            positions = await db.PlantPositions.Where(p => p.PlantingRowId == rowId).OrderBy(p => p.PositionCode).Select(p => p.Id).ToListAsync();
        }

        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        using var ownerClient = CreateBearerClient(owner.Token);

        var reason500 = new string('R', 500);
        using var okResp = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[positions[0]],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            initialStatus = "Dead",
            statusEffectiveDate = todayStr,
            statusReason = $"  {reason500}  ",
            notes = new string(' ', 600)
        });
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var okDto = await okResp.Content.ReadFromJsonAsync<RegisterPlantsResponse>(_jsonOptions);
        var createdId = okDto!.RegisteredPlantIds.Single();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == createdId);
            Assert.Multiple(() =>
            {
                Assert.That(dbPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
                Assert.That(dbPlant.StatusEffectiveDate, Is.EqualTo(today));
                Assert.That(dbPlant.StatusReason, Is.EqualTo(reason500));
                Assert.That(dbPlant.Notes, Is.Null);
            });
        }

        using var badReason501 = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[positions[1]],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            initialStatus = "Dead",
            statusEffectiveDate = todayStr,
            statusReason = $"  {new string('R', 501)}  "
        });
        await AssertValidationProblemAsync(badReason501, ("statusReason", "Plant.Reason.TooLong"));

        using var badNotes501 = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[positions[2]],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            notes = $"  {new string('N', 501)}  "
        });
        await AssertValidationProblemAsync(badNotes501, ("notes", "Plant.Notes.TooLong"));
    }

    [Test]
    public async Task RegisterPlants_CooperativeSpatialLock_AndExternalLockTimeoutReturns409ConcurrencyConflict()
    {
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 1. Concurrent Active pair
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var seedA = await SeedEmptyHierarchyForPlantAsync(ownerA.UserId);
        var barrierA = new SpatialLockBarrier();
        using (var coopFactoryA = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<ISpatialTransactionManager>();
            s.AddScoped<ISpatialTransactionManager>(sp => new CoordinatedBarrierSpatialTransactionManager(new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>()), barrierA));
        })))
        {
            using var c1 = CreateBearerClient(ownerA.Token, coopFactoryA);
            using var c2 = CreateBearerClient(ownerA.Token, coopFactoryA);
            var body = new { mode = "SelectedPositions", positionIds = (Guid[])[seedA.PositionId], varietyId = seedA.VarietyId, plantingDate = todayStr };
            var resps = await Task.WhenAll(
                c1.PostAsJsonAsync($"/api/orchards/{seedA.OrchardId}/plants/registrations", body),
                c2.PostAsJsonAsync($"/api/orchards/{seedA.OrchardId}/plants/registrations", body));
            try
            {
                Assert.That(barrierA.LoserArrivedWhileWinnerHeldLock, Is.True);
                Assert.That(resps.Select(r => r.StatusCode), Is.EquivalentTo(_createdAndConflict));
                await AssertProblemDetailsCodeAsync(resps.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "Plant.AllPositionsOccupied");
            }
            finally
            {
                foreach (var r in resps)
                {
                    r.Dispose();
                }
            }
        }

        // 2. Concurrent Dead pair
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seedB = await SeedEmptyHierarchyForPlantAsync(ownerB.UserId);
        var barrierB = new SpatialLockBarrier();
        using (var coopFactoryB = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<ISpatialTransactionManager>();
            s.AddScoped<ISpatialTransactionManager>(sp => new CoordinatedBarrierSpatialTransactionManager(new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>()), barrierB));
        })))
        {
            using var c1 = CreateBearerClient(ownerB.Token, coopFactoryB);
            using var c2 = CreateBearerClient(ownerB.Token, coopFactoryB);
            var body = new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seedB.PositionId],
                varietyId = seedB.VarietyId,
                plantingDate = todayStr,
                initialStatus = "Dead",
                statusEffectiveDate = todayStr,
                statusReason = "Concurrent dead"
            };
            var resps = await Task.WhenAll(
                c1.PostAsJsonAsync($"/api/orchards/{seedB.OrchardId}/plants/registrations", body),
                c2.PostAsJsonAsync($"/api/orchards/{seedB.OrchardId}/plants/registrations", body));
            try
            {
                Assert.That(barrierB.LoserArrivedWhileWinnerHeldLock, Is.True);
                Assert.That(resps.Select(r => r.StatusCode), Is.EquivalentTo(_createdAndConflict));
                await AssertProblemDetailsCodeAsync(resps.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "Plant.PositionRequiresReplacement");
            }
            finally
            {
                foreach (var r in resps)
                {
                    r.Dispose();
                }
            }
        }

        // 3. External lock held > 5000ms -> 409 Common.ConcurrencyConflict
        var ownerC = await _client.CreateAndLoginUserAsync(_factory);
        var seedC = await SeedEmptyHierarchyForPlantAsync(ownerC.UserId);
        using (var lockScope = _factory.Services.CreateScope())
        {
            var txManager = lockScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();
            await using var heldLock = await txManager.BeginSpatialTransactionAsync(seedC.OrchardId);
            Assert.That(heldLock.IsAcquired, Is.True);

            using var clientC = CreateBearerClient(ownerC.Token);
            clientC.DefaultRequestHeaders.Add(ExternalLockDiagnosticHeader, "true");
            using var timeoutResp = await clientC.PostAsJsonAsync($"/api/orchards/{seedC.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seedC.PositionId],
                varietyId = seedC.VarietyId,
                plantingDate = todayStr
            });
            var failureDiagnostics = (int)timeoutResp.StatusCode >= 500
                ? await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(timeoutResp)
                : null;
            await AssertProblemDetailsCodeAsync(timeoutResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code, failureDiagnostics);
            await heldLock.CommitAsync();
        }

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == seedC.PositionId), Is.False);
    }

    [Test]
    public async Task RegisterPlants_TransactionRollback_RestrictDeleteAndCheckConstraintLifecycleStatus547()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId, extraPositionsCount: 1);
        var emptyPos2 = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 10);
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        int plantsBefore;
        int auditsBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            plantsBefore = await db.Plants.AsNoTracking().CountAsync();
            auditsBefore = await db.ChangeHistories.AsNoTracking().CountAsync();
        }

        var rollbackState = new RollbackState();
        using (var rollbackFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<ISpatialTransactionManager>();
            s.AddScoped<ISpatialTransactionManager>(sp =>
                new TrackingRollbackSpatialTransactionManager(new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>()), rollbackState));
            s.RemoveAll<IPlantRepository>();
            s.AddScoped<IPlantRepository>(sp =>
            {
                var db = sp.GetRequiredService<ApplicationDbContext>();
                return new FailingPlantRepository(new PlantRepository(db), rollbackState, failOnAddCount: 2);
            });
        })))
        {
            using var rbClient = CreateBearerClient(owner.Token, rollbackFactory);
            using var rbResp = await rbClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seeded.PositionId, emptyPos2],
                varietyId = seeded.VarietyId,
                plantingDate = todayStr
            });
            Assert.That(rbResp.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(rollbackState.RollbackCalled, Is.True);
            Assert.That(rollbackState.CommitCalled, Is.False);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().CountAsync(), Is.EqualTo(plantsBefore));
            Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(), Is.EqualTo(auditsBefore));

            var realPlant = Plant.Create(seeded.PositionId, seeded.VarietyId, today.AddDays(-1), today).Value;
            db.Plants.Add(realPlant);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var exPos = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("DELETE FROM [PlantPositions] WHERE [Id] = {0}", seeded.PositionId));
            Assert.That(exPos!.Number, Is.EqualTo(547));
            Assert.That(exPos.Message, Does.Contain("FK_Plants_PlantPositions_PlantPositionId"));

            var exVar = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("DELETE FROM [Varieties] WHERE [Id] = {0}", seeded.VarietyId));
            Assert.That(exVar!.Number, Is.EqualTo(547));
            Assert.That(exVar.Message, Does.Contain("FK_Plants_Varieties_VarietyId"));

            var exCkInsert = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO [Plants] ([Id], [PlantPositionId], [VarietyId], [PlantingDate], [LifecycleStatus], [StatusEffectiveDate]) VALUES ({0}, {1}, {2}, {3}, N'BogusLifecycle', {3})",
                    Guid.NewGuid(), emptyPos2, seeded.VarietyId, today));
            Assert.That(exCkInsert!.Number, Is.EqualTo(547));
            Assert.That(exCkInsert.Message, Does.Contain("CK_Plants_LifecycleStatus"));

            var exCkUpdate = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("UPDATE [Plants] SET [LifecycleStatus] = N'BogusLifecycle' WHERE [Id] = {0}", realPlant.Id));
            Assert.That(exCkUpdate!.Number, Is.EqualTo(547));
            Assert.That(exCkUpdate.Message, Does.Contain("CK_Plants_LifecycleStatus"));
        }
    }
}
