using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI4CropSeasonAndCareTaskParityGapTests
{
    [Test]
    public async Task IT_CTK_009_CreateRoutine_PersistsLinkedAndUnlinkedTasksWithCreateChangeHistoryAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, toolStock: 3, materialStock: 7m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        await _factory.Services.OpenDueWindowAsync(env.RecurringExpectedCareId!.Value, tomorrow, tomorrow);

        var req = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.RecurringExpectedCareId,
            WorkInstructions = "Spray leaves carefully",
            Notes = "  Morning shift  ",
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 1m },
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 5m }
            ]
        };

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", req);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await resp.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;

        // Unlinked task variant (ExpectedCareId = null) with untrimmed Notes
        var unlinkedResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = null,
            Notes = "  Unlinked note  "
        });
        Assert.That(unlinkedResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var unlinkedCreated = (await unlinkedResp.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == created.Id);
        var dbUnlinked = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == unlinkedCreated.Id);
        var tool = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
        var mat = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var audits = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == created.Id).ToListAsync();

        var locationPath = resp.Headers.Location is { IsAbsoluteUri: true } absUri
            ? absUri.PathAndQuery
            : resp.Headers.Location?.ToString();

        Assert.Multiple(() =>
        {
            Assert.That(locationPath, Is.EqualTo($"/api/care-tasks/{created.Id}"));
            Assert.That(created.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(Convert.FromBase64String(created.RowVersion), Has.Length.EqualTo(8));

            Assert.That(dbTask.MemberOrchardId, Is.EqualTo(env.OrchardId));
            Assert.That(dbTask.TargetZoneId, Is.EqualTo(env.ZoneId));
            Assert.That(dbTask.Resources, Has.Count.EqualTo(2));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(1m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(2m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(5m));

            Assert.That(audits, Has.Count.EqualTo(1));
            Assert.That(audits[0].Action, Is.EqualTo("Create"));
            Assert.That(audits[0].ChangedFields, Is.EqualTo("TaskType,TargetScope,Status,ExecutionDate"));
            Assert.That(audits[0].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(audits[0].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audits[0].ClientIp, Is.Not.Null.And.Not.Empty);

            Assert.That(dbUnlinked.ExpectedCareId, Is.Null);
            Assert.That(dbUnlinked.CycleIntervalDays, Is.Null);
            Assert.That(dbUnlinked.Notes, Is.EqualTo("Unlinked note"));
        });
    }

    [Test]
    public async Task IT_CTK_010_CreateRoutine_PersistsRowPlantSpecificPlantsAndMasksForeignOrCrossOrchardTargets()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true, seedSecondPlantInZone: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        var respRow = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Row,
            TargetRowId = envA.RowId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        });
        var respPlant = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Plant,
            TargetPlantId = envA.PlantId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        });
        var respSpecific = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = envA.ZoneId,
            SpecificPlantIds = [envA.PlantId, envA.SecondPlantId!.Value],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        });

        Assert.Multiple(() =>
        {
            Assert.That(respRow.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(respPlant.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(respSpecific.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        });

        // Foreign Zone / Row / Plant / mixed SpecificPlants
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envB.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "Zone.NotFound");

        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Row,
            TargetRowId = envB.RowId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "PlantingRow.NotFound");

        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Plant,
            TargetPlantId = envB.PlantId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "Plant.NotFound");

        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = envA.ZoneId,
            SpecificPlantIds = [envA.PlantId, envB.PlantId],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "Plant.NotFound");

        var specificCreated = (await respSpecific.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plantLinks = await db.CareTaskPlants.AsNoTracking().Where(p => p.CareTaskId == specificCreated.Id).ToListAsync();
        var totalTasksInSeason = await db.CareTasks.CountAsync(t => t.CropSeasonId == envA.CropSeasonId);
        Assert.Multiple(() =>
        {
            Assert.That(plantLinks, Has.Count.EqualTo(2));
            Assert.That(totalTasksInSeason, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task IT_CTK_011_CreateRoutine_RejectsInvalidSeasonStageExpectedCareAndInventoryRefsWithZeroWrites()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true);
        var (tokTrans, _, envTransitioned) = await CreateOwnedEnvironmentAsync(seedSeason: false);
        var (tokClosed, _, envClosed) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        Guid closedSeasonId;
        Guid closedStageId;
        Guid nonActiveStageId;
        Guid transitionedSeasonId;
        Guid activeStageAfterTransitionId;
        Guid closedStageExpectedCareId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var csClosed = await db.CropSeasons.Include(s => s.Stages).SingleAsync(s => s.Id == envClosed.CropSeasonId);
            closedStageId = csClosed.Stages.First(s => s.Status == CropSeasonStageStatus.Active).Id;
            csClosed.CloseSeason(new DateOnly(2026, 12, 1), allTasksFinishedOrCancelled: true);

            var csA = await db.CropSeasons.Include(s => s.Stages).SingleAsync(s => s.Id == envA.CropSeasonId);
            nonActiveStageId = csA.Stages.First(s => s.Status == CropSeasonStageStatus.NotStarted).Id;

            var zoneTrans = await db.Zones.SingleAsync(z => z.Id == envTransitioned.ZoneId);
            var lcTrans = await db.VarietyLifecycles
                .Include(l => l.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == envTransitioned.LifecycleId);

            var csTrans = CropSeason.Create(
                zoneTrans.Id,
                envTransitioned.VarietyId,
                envTransitioned.LifecycleStageId,
                lcTrans.Id,
                envTransitioned.InitialSeasonalStageId,
                "Transitioned Season",
                new DateOnly(2026, 11, 15),
                new DateOnly(2027, 5, 15),
                lcTrans,
                zoneTrans).Value;
            var applyTransResult = csTrans.ApplyCarePlan(
                csTrans.StartDate,
                new Dictionary<Guid, DateOnly> { [envTransitioned.OneTimeActionId] = csTrans.StartDate.AddDays(5) });
            Assert.That(applyTransResult.IsSuccess, Is.True, () => $"ApplyCarePlan setup failed: {applyTransResult.Error.Code}");

            var stage1 = csTrans.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
            var stage2 = csTrans.Stages.Single(s => s.Status == CropSeasonStageStatus.NotStarted);
            closedStageExpectedCareId = stage1.ExpectedCares.First().Id;
            var transResult = csTrans.ReviewStageTransition(
                stage1.Id,
                csTrans.StartDate,
                "Advance stage to test other-stage ExpectedCareId rejection",
                StageReviewDecision.Transition,
                reason: null,
                nextReviewDate: null,
                allTasksFinishedOrCancelled: true);
            Assert.That(transResult.IsSuccess, Is.True, () => $"Stage transition setup failed: {transResult.Error.Code}");

            db.CropSeasons.Add(csTrans);
            transitionedSeasonId = csTrans.Id;
            activeStageAfterTransitionId = stage2.Id;

            await db.SaveChangesAsync();
            closedSeasonId = csClosed.Id;
        }

        // 1. Missing/foreign CropSeason
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = Guid.NewGuid(),
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envB.CropSeasonId,
            CropSeasonStageId = envB.CropSeasonStageId
        }), HttpStatusCode.NotFound, "CropSeason.NotFound");

        // 2. Closed CropSeason
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokClosed);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envClosed.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = closedSeasonId,
            CropSeasonStageId = closedStageId
        }), HttpStatusCode.Conflict, "CareTask.CropSeasonNotActive");

        // 3. Missing CropSeasonStage
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = Guid.NewGuid()
        }), HttpStatusCode.NotFound, "CropSeason.StageNotFound");

        // 4. Non-active CropSeasonStage
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = nonActiveStageId
        }), HttpStatusCode.BadRequest, "CareTask.CrossOrchardTarget");

        // 5. Missing/foreign ExpectedCareId
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId,
            ExpectedCareId = Guid.NewGuid()
        }), HttpStatusCode.NotFound, "CropSeason.CareActionNotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId,
            ExpectedCareId = envB.RecurringExpectedCareId
        }), HttpStatusCode.NotFound, "CropSeason.CareActionNotFound");

        // 6. ExpectedCareId belonging to another stage
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokTrans);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envTransitioned.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = transitionedSeasonId,
            CropSeasonStageId = activeStageAfterTransitionId,
            ExpectedCareId = closedStageExpectedCareId
        }), HttpStatusCode.BadRequest, "CareTask.CrossOrchardTarget");

        // 7. Missing & foreign InventoryItemId
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 1m }]
        }), HttpStatusCode.NotFound, "InventoryItem.NotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = envB.MaterialItemId, PlannedQuantity = 1m }]
        }), HttpStatusCode.NotFound, "InventoryItem.NotFound");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.CareTasks.CountAsync(t =>
            t.CropSeasonId == envA.CropSeasonId ||
            t.CropSeasonId == closedSeasonId ||
            t.CropSeasonId == transitionedSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CTK_012_CreateRoutine_RoleGuardsCrossZoneSpecificPlantsFractionalToolValidationAndBindingErrors()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, toolStock: 5, seedSeason: true, applyCarePlan: true);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        // Seed plant owned by same owner in ZoneSouth (SecondaryZoneId)
        Guid southPlantId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowSouth = PlantingRow.Create(env.SecondaryZoneId, "Row South",
                _geometryFactory.CreateLineString([new Coordinate(106.021, 10.021), new Coordinate(106.025, 10.025)]));
            var posSouth = PlantPosition.Create(rowSouth.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.022, 10.022)));
            var southPlant = Plant.Create(posSouth.Id, env.VarietyId, new DateOnly(2026, 1, 1), TimeProvider.System.GetVietnamToday()).Value;
            db.PlantingRows.Add(rowSouth);
#if !NAME_KEY_DROP
            db.Entry(rowSouth).Property<string>("RowCode").CurrentValue = $"RS_{Guid.NewGuid():N}"[..9].ToUpperInvariant();
#endif
            db.PlantPositions.Add(posSouth);
            db.Plants.Add(southPlant);
            await db.SaveChangesAsync();
            southPlantId = southPlant.Id;
        }

        var baselineReq = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        };

        // 401 & 403 roles
        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", baselineReq),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", baselineReq),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", baselineReq),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // (a) Owned cross-zone SpecificPlants mismatch -> 400 CareTask.CrossOrchardTarget
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = env.ZoneId,
            SpecificPlantIds = [env.PlantId, southPlantId],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        }), HttpStatusCode.BadRequest, "CareTask.CrossOrchardTarget");

        // (b) Fractional ReusableTool -> 400 CareTask.InvalidResourceQuantity
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 1.5m }]
        }), HttpStatusCode.BadRequest, "CareTask.InvalidResourceQuantity");

        // (c) FluentValidation invalids (missing scope target ID via null/omitted wire JSON — NOT Guid.Empty)
        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, "/api/care-tasks", $$"""
        {
            "targetScope": "Zone",
            "executionDate": "{{tomorrow:yyyy-MM-dd}}",
            "executionMethod": "Personal",
            "cropSeasonId": "{{env.CropSeasonId}}",
            "cropSeasonStageId": "{{env.CropSeasonStageId}}"
        }
        """), "targetZoneId", "CareTask.TargetZoneId.Required");

        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, "/api/care-tasks", $$"""
        {
            "targetScope": 999,
            "targetZoneId": "{{env.ZoneId}}",
            "executionDate": "{{tomorrow:yyyy-MM-dd}}",
            "executionMethod": 999,
            "cropSeasonId": "{{env.CropSeasonId}}",
            "cropSeasonStageId": "{{env.CropSeasonStageId}}"
        }
        """), "targetScope", "CareTask.TargetScope.InvalidValue");

        await AssertValidationProblemAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = env.ZoneId,
            SpecificPlantIds = [env.PlantId, env.PlantId],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        }), "specificPlantIds", "CareTask.SpecificPlantIds.DuplicateItem");

        var badCombinedResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            WorkInstructions = new string('W', 2001),
            Notes = new string('N', 1001),
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0m },
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0.00001m }
            ]
        });
        Assert.That(badCombinedResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var combinedDoc = JsonDocument.Parse(await badCombinedResp.Content.ReadAsStringAsync()))
        {
            var items = combinedDoc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.Multiple(() =>
            {
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.PlannedResources.DuplicateItem"), Is.True);
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.PlannedResources.InvalidQuantity"), Is.True);
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.WorkInstructions.TooLong"), Is.True);
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.Notes.TooLong"), Is.True);
            });
        }

        // (d) Model binding type mismatches + malformed JSON
        await AssertModelBindingTypeMismatchAsync(await PostRawJsonAsync(_client, "/api/care-tasks", $$"""
        {
            "targetScope": "Zone",
            "targetZoneId": "{{env.ZoneId}}",
            "executionDate": [],
            "executionMethod": "Personal",
            "cropSeasonId": "{{env.CropSeasonId}}",
            "cropSeasonStageId": "{{env.CropSeasonStageId}}"
        }
        """), "executionDate");

        await AssertModelBindingTypeMismatchAsync(await PostRawJsonAsync(_client, "/api/care-tasks", $$"""
        {
            "targetScope": "Zone",
            "targetZoneId": "{{env.ZoneId}}",
            "executionDate": "{{tomorrow:yyyy-MM-dd}}",
            "executionMethod": "Personal",
            "cropSeasonId": "{{env.CropSeasonId}}",
            "cropSeasonStageId": "{{env.CropSeasonStageId}}",
            "plannedResources": [{ "inventoryItemId": "{{env.MaterialItemId}}", "plannedQuantity": "abc" }]
        }
        """), "plannedResources[0].plannedQuantity");

        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, "/api/care-tasks", "{ invalid_json }"),
            string.Empty, "Common.InvalidJsonFormat");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.CareTasks.CountAsync(t => t.CropSeasonId == env.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CTK_013_CreateRoutine_VietnamMidnightSameDayAndWhitespaceTrimmingOrClear()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        await using var baseFactory = CreateIsolatedClockBaseFactory(clock);
        await using var hostFactory = CreateIsolatedClockHostFactory(baseFactory, clock);
        using var client = hostFactory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var vnToday = new DateOnly(2026, 11, 1);
        var env = await SeedEnvironmentAsync(baseFactory, ownerId, materialStock: 20m, seedSeason: true, applyCarePlan: true,
            startDate: vnToday.AddDays(-5), endDate: new DateOnly(2027, 5, 1));

        var respTrimmed = await client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = vnToday,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.OneTimeExpectedCareId,
            Notes = "  Trim me  ",
            PlannedResources = []
        });
        var respWhitespace = await client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = vnToday,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.OneTimeExpectedCareId,
            Notes = "   ",
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 2m }]
        });

        Assert.That(respTrimmed.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(respWhitespace.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var idTrimmed = (await respTrimmed.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!.Id;
        var idWhitespace = (await respWhitespace.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!.Id;

        using var scope = baseFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var t1 = await db.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == idTrimmed);
        var t2 = await db.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == idWhitespace);

        Assert.Multiple(() =>
        {
            Assert.That(t1.ExecutionDate, Is.EqualTo(vnToday));
            Assert.That(t1.Notes, Is.EqualTo("Trim me"));
            Assert.That(t1.Resources, Is.Empty, "Explicit PlannedResources=[] must skip baseline defaults.");
            Assert.That(t2.ExecutionDate, Is.EqualTo(vnToday));
            Assert.That(t2.Notes, Is.Null);
            Assert.That(t2.Resources.Single().PlannedQuantity, Is.EqualTo(2m), "Explicit list must override baseline default.");
        });
    }

    [Test]
    public async Task IT_CTK_014_CreateRoutine_DefaultResourcesVsEmptyOverrideUnlinkedAndCumulativeShortage()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var env = await SeedEnvironmentAsync(ownerId, materialStock: 6m, seedSeason: true, applyCarePlan: true,
            startDate: tomorrow.AddDays(-5));

        // (a) Linked OneTimeAction (default MaterialFertilizer = 5m) with omitted/null PlannedResources
        var respDefault1 = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.OneTimeExpectedCareId,
            PlannedResources = null
        });
        // Second call pushes pool reserve 5m -> 10m against OnHand = 6m -> ShortageWarning = 4m
        var respDefault2 = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.OneTimeExpectedCareId,
            PlannedResources = null
        });
        // (b) Linked OneTimeAction with explicit []
        var respOverrideEmpty = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.OneTimeExpectedCareId,
            PlannedResources = []
        });
        // (c) Unlinked ExpectedCareId = null with PlannedResources = null
        var respUnlinked = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = null,
            PlannedResources = null
        });

        Assert.Multiple(() =>
        {
            Assert.That(respDefault1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(respDefault2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(respOverrideEmpty.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(respUnlinked.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        });

        var c1 = (await respDefault1.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;
        var c2 = (await respDefault2.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;
        var c3 = (await respOverrideEmpty.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;
        var c4 = (await respUnlinked.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var t1 = await db.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == c1.Id);
        var t3 = await db.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == c3.Id);
        var t4 = await db.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == c4.Id);
        var mat = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);

        Assert.Multiple(() =>
        {
            Assert.That(c1.ShortageWarnings, Is.Empty);
            Assert.That(c2.ShortageWarnings, Has.Count.EqualTo(1));
            Assert.That(c2.ShortageWarnings[0].InventoryItemId, Is.EqualTo(env.MaterialItemId));
            Assert.That(c2.ShortageWarnings[0].ShortageQuantity, Is.EqualTo(4m));

            Assert.That(t1.Resources, Has.Count.EqualTo(1));
            Assert.That(t1.Resources.Single().PlannedQuantity, Is.EqualTo(5m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(10m));

            Assert.That(t3.Resources, Is.Empty);
            Assert.That(t4.Resources, Is.Empty);
            Assert.That(t4.CycleIntervalDays, Is.Null);
        });
    }

    [Test]
    public async Task IT_CTK_016_CycleInterval_EffectiveCutoffTodayVsTomorrowAndImmutablePostCreateSnapshot()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        await SetRecurringOccurrenceWindowAsync(env, today.AddDays(1));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plan = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "7 days", "10 days", "Cut-off today", today, newCycleIntervalDays: 10);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "10 days", "25 days", "Future excluded", today.AddDays(1), newCycleIntervalDays: 25);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "10 days", "Text note", "Text only ignored", today, newCycleIntervalDays: null);
            await db.SaveChangesAsync();
        }

        await _factory.Services.OpenDueWindowAsync(env.RecurringExpectedCareId!.Value, today.AddDays(1), today.AddDays(1));

        var createResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = today.AddDays(1),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.RecurringExpectedCareId
        });
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var taskId = (await createResp.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!.Id;

        var detailInitial = (await (await _client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;

        // Insert newer structural adjustment = 5 effective today AFTER task creation
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plan = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "10 days", "5 days", "Post-create plan change", today, newCycleIntervalDays: 5);
            await db.SaveChangesAsync();
        }

        var detailAfter = (await (await _client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);

        Assert.Multiple(() =>
        {
            Assert.That(detailInitial.CycleIntervalDays, Is.EqualTo(10));
            Assert.That(detailAfter.CycleIntervalDays, Is.EqualTo(10));
            Assert.That(dbTask.CycleIntervalDays, Is.EqualTo(10));
        });
    }

    [Test]
    public async Task IT_CTK_017_CycleInterval_NonPositiveAdjustmentsZeroAndNegativeOne_Return400WithZeroWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envZero = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var (tokNeg, _, envNeg) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        await SetRecurringOccurrenceWindowAsync(envZero, today.AddDays(1));
        await SetRecurringOccurrenceWindowAsync(envNeg, today.AddDays(1));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var planZero = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == envZero.CropSeasonId);
            AddAdjustment(db, planZero, envZero.CropSeasonStageId, envZero.RecurringActionId, "7", "14", "Older valid", today.AddDays(-5), newCycleIntervalDays: 14);
            AddAdjustment(db, planZero, envZero.CropSeasonStageId, envZero.RecurringActionId, "14", "0", "Invalid zero", today, newCycleIntervalDays: 0);

            var planNeg = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == envNeg.CropSeasonId);
            AddAdjustment(db, planNeg, envNeg.CropSeasonStageId, envNeg.RecurringActionId, "7", "-1", "Invalid negative", today, newCycleIntervalDays: -1);
            await db.SaveChangesAsync();
        }

        await _factory.Services.OpenDueWindowAsync(envZero.RecurringExpectedCareId!.Value, today.AddDays(1), today.AddDays(1));
        await _factory.Services.OpenDueWindowAsync(envNeg.RecurringExpectedCareId!.Value, today.AddDays(1), today.AddDays(1));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respZero = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envZero.ZoneId,
            ExecutionDate = today.AddDays(1),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envZero.CropSeasonId,
            CropSeasonStageId = envZero.CropSeasonStageId,
            ExpectedCareId = envZero.RecurringExpectedCareId
        });
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokNeg);
        var respNeg = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envNeg.ZoneId,
            ExecutionDate = today.AddDays(1),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envNeg.CropSeasonId,
            CropSeasonStageId = envNeg.CropSeasonStageId,
            ExpectedCareId = envNeg.RecurringExpectedCareId
        });

        await AssertProblemDetailsAsync(respZero, HttpStatusCode.BadRequest, "CareTask.InvalidStructuralAdjustmentInterval");
        await AssertProblemDetailsAsync(respNeg, HttpStatusCode.BadRequest, "CareTask.InvalidStructuralAdjustmentInterval");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.CareTasks.CountAsync(t => t.CropSeasonId == envZero.CropSeasonId || t.CropSeasonId == envNeg.CropSeasonId),
            Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CTK_018_CycleInterval_TiedWinningAdjustments_Returns400AmbiguousWithZeroWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        await SetRecurringOccurrenceWindowAsync(env, today.AddDays(1));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plan = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "7", "14", "Tie A", today, newCycleIntervalDays: 14);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "7", "21", "Tie B", today, newCycleIntervalDays: 21);
            await db.SaveChangesAsync();
        }

        await _factory.Services.OpenDueWindowAsync(env.RecurringExpectedCareId!.Value, today.AddDays(1), today.AddDays(1));

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = today.AddDays(1),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.RecurringExpectedCareId
        });

        await AssertProblemDetailsAsync(resp, HttpStatusCode.BadRequest, "CareTask.AmbiguousCarePlanAdjustment");
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.CareTasks.CountAsync(t => t.CropSeasonId == env.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CTK_019_CreateRoutine_EmitsShortageWarningsAndRollsBackAtomicallyOnPrecommitFault()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, toolStock: 3, materialStock: 7m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        var lowStockResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 5m },
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 10m }
            ]
        });
        Assert.That(lowStockResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await lowStockResp.Content.ReadFromJsonAsync<CreateCareTaskResponse>(_jsonOptions))!;

        using (var midScope = _factory.Services.CreateScope())
        {
            var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var toolMid = await midDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
            var matMid = await midDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
            Assert.Multiple(() =>
            {
                Assert.That(created.ShortageWarnings.Single(w => w.InventoryItemId == env.ToolItemId).ShortageQuantity, Is.EqualTo(2m));
                Assert.That(created.ShortageWarnings.Single(w => w.InventoryItemId == env.MaterialItemId).ShortageQuantity, Is.EqualTo(3m));
                Assert.That(toolMid.AvailableQuantity, Is.EqualTo(0m));
                Assert.That(toolMid.ReservedQuantity, Is.EqualTo(3m));
                Assert.That(matMid.ReservedQuantity, Is.EqualTo(10m));
            });
        }

        // Fault second valid create on commit
        _interceptor.ArmNextCommitFault();
        var faultResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow.AddDays(1),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }]
        });
        await AssertProblemDetailsAsync(faultResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(1));

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var matAfter = await afterDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var tasksCountAfter = await afterDb.CareTasks.CountAsync(t => t.CropSeasonId == env.CropSeasonId);
        Assert.Multiple(() =>
        {
            Assert.That(tasksCountAfter, Is.EqualTo(1));
            Assert.That(matAfter.ReservedQuantity, Is.EqualTo(10m), "Material reserve delta from faulted create must roll back.");
        });
    }
}
