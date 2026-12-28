using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class CareTasksControllerTests
{
    [Test]
    public async Task CreateRoutine_HappyPath_Returns201CreatedWithLocationAndDeferredRowVersion()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        var request = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            WorkInstructions = "Hướng dẫn bón phân khu 1",
            Notes = "Ghi chú ban đầu",
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 },
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 5m }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/care-tasks", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var location = response.Headers.Location;
        Assert.That(location, Is.Not.Null);

        var body = await response.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(body!.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(location!.ToString(), Does.Contain($"/api/care-tasks/{body.Id}"));
            Assert.That(Convert.FromBase64String(body.RowVersion), Has.Length.EqualTo(8));
            Assert.That(body.Status, Is.EqualTo(CareTaskStatus.Scheduled));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == body!.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.MemberOrchardId, Is.EqualTo(env.OrchardId));
            Assert.That(persisted.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(persisted.TargetZoneId, Is.EqualTo(env.ZoneId));
            Assert.That(persisted.Resources, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task CreateRoutine_TargetScopePlant_ValidAndForeignMasking()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        // Case A: Valid plant in owner's orchard -> 201 Created with full relations verified
        var reqValid = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Plant,
            TargetPlantId = env.PlantId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        };

        var respValid = await _client.PostAsJsonAsync("/api/care-tasks", reqValid);
        Assert.That(respValid.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var validBody = await respValid.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(validBody, Is.Not.Null);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var created = await db.CareTasks
                .Include(t => t.TargetPlant!).ThenInclude(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(t => t.Id == validBody!.Id);
            Assert.Multiple(() =>
            {
                Assert.That(created.TargetScope, Is.EqualTo(CareTaskTargetScope.Plant));
                Assert.That(created.TargetPlantId, Is.EqualTo(env.PlantId));
                Assert.That(created.TargetPlant!.PlantPosition!.PlantingRow!.Id, Is.EqualTo(env.RowId));
                Assert.That(created.TargetPlant!.PlantPosition!.PlantingRow!.Zone!.Id, Is.EqualTo(env.ZoneId));
            });
        }

        // Case B: Foreign plant from another orchard -> 404 NotFound with PlantErrors.NotFound masking
        var reqForeign = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Plant,
            TargetPlantId = env.ForeignPlantId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        };

        var respForeign = await _client.PostAsJsonAsync("/api/care-tasks", reqForeign);
        Assert.That(respForeign.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await respForeign.Content.ReadAsStringAsync();
        Assert.That(problem, Does.Contain(PlantErrors.NotFound(env.ForeignPlantId).Code));
    }

    [Test]
    public async Task CreateRoutine_TargetScopeSpecificPlants_ValidAndForeignMasking()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        // Case A: Valid specific plant in owner's zone -> 201 Created
        var reqValid = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = env.ZoneId,
            SpecificPlantIds = [env.PlantId],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        };

        var respValid = await _client.PostAsJsonAsync("/api/care-tasks", reqValid);
        Assert.That(respValid.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Case B: Specific plants containing foreign plant from another orchard -> 404 NotFound
        var reqForeign = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = env.ZoneId,
            SpecificPlantIds = [env.PlantId, env.ForeignPlantId],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        };

        var respForeign = await _client.PostAsJsonAsync("/api/care-tasks", reqForeign);
        Assert.That(respForeign.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await respForeign.Content.ReadAsStringAsync();
        Assert.That(problem, Does.Contain(PlantErrors.NotFound(env.ForeignPlantId).Code));
    }

    [Test]
    public async Task CreateRoutine_WhenCropSeasonOrStageNotActive_Returns409Or400()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        // Subcase 1: Closed CropSeason returns 409 Conflict
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.SingleAsync(s => s.Id == env.CropSeasonId);
            typeof(CropSeason).GetProperty(nameof(CropSeason.Status))!.SetValue(season, CropSeasonStatus.Closed);
            await db.SaveChangesAsync();
        }

        var reqClosedSeason = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        };

        var respClosed = await _client.PostAsJsonAsync("/api/care-tasks", reqClosedSeason);
        Assert.That(respClosed.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        // Reset season to Active and set Stage to NotStarted
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.Include(s => s.Stages).SingleAsync(s => s.Id == env.CropSeasonId);
            typeof(CropSeason).GetProperty(nameof(CropSeason.Status))!.SetValue(season, CropSeasonStatus.Active);
            var stage = season.Stages.Single(st => st.Id == env.CropSeasonStageId);
            typeof(CropSeasonStage).GetProperty(nameof(CropSeasonStage.Status))!.SetValue(stage, CropSeasonStageStatus.NotStarted);
            await db.SaveChangesAsync();
        }

        var reqInactiveStage = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        };

        var respInactiveStage = await _client.PostAsJsonAsync("/api/care-tasks", reqInactiveStage);
        Assert.That(respInactiveStage.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await respInactiveStage.Content.ReadAsStringAsync();
        Assert.That(problem, Does.Contain(CareTaskErrors.CrossOrchardTarget.Code));
    }




    [Test]
    public async Task CreateRoutine_WithLinkedDefaultsMatrix_AppliesExpectedDefaultsOrPropagatesErrors()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var tomorrow = today.AddDays(1);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
            .SingleAsync(s => s.Id == env.CropSeasonId);
        var expectedCare = season.Stages.SelectMany(st => st.ExpectedCares)
            .First(ec => ec.CareAction?.Recurrence == CareActionRecurrence.Recurring);

        var unmappedInputProduct = InputProduct.Create($"Unmapped input {env.OrchardId:N}", "Fertilizer", "Bag");
        db.InputProducts.Add(unmappedInputProduct);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultInputProductId))!.SetValue(expectedCare.CareAction, unmappedInputProduct.Id);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultQuantity))!.SetValue(expectedCare.CareAction, 2m);
        await db.SaveChangesAsync();

        var reqMissingDefault = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = expectedCare.ExpectedDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = null
        };

        // Moving the linked occurrence later requires PHI evidence.
        using var respPhiDenied = await _client.PostAsJsonAsync("/api/care-tasks", reqMissingDefault with
        {
            ExecutionDate = expectedCare.ExpectedDate.AddDays(1)
        });
        Assert.That(respPhiDenied.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var phiProblem = await respPhiDenied.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.That(phiProblem.GetProperty("errorCode").GetString(), Is.EqualTo("CarePlanAdjustment.PhiEvidenceInsufficient"));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskExists = await verifyDb.CareTasks.AnyAsync(task => task.CropSeasonId == env.CropSeasonId);
            var persistedOccurrence = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(care => care.Id == expectedCare.Id);
            Assert.Multiple(() =>
            {
                Assert.That(taskExists, Is.False);
                Assert.That(persistedOccurrence.ExpectedDate, Is.EqualTo(expectedCare.ExpectedDate));
                Assert.That(persistedOccurrence.ComplianceStatus, Is.EqualTo(expectedCare.ComplianceStatus));
                Assert.That(persistedOccurrence.OccurrenceNumber, Is.EqualTo(expectedCare.OccurrenceNumber));
                Assert.That(persistedOccurrence.RowVersion, Is.EqualTo(expectedCare.RowVersion));
            });
        }

        // Case A: Unmapped default InputProduct in orchard inventory succeeds with 0 auto-planned resources
        var respMissing = await _client.PostAsJsonAsync("/api/care-tasks", reqMissingDefault);
        Assert.That(respMissing.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var unmappedBody = await respMissing.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(unmappedBody, Is.Not.Null);
        using (var unmappedScope = _factory.Services.CreateScope())
        {
            var unmappedDb = unmappedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskUnmapped = await unmappedDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == unmappedBody!.Id);
            Assert.That(taskUnmapped.Resources, Is.Empty);
        }

        // Case B: Fractional tool default quantity returns 400 BadRequest
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultInputProductId))!.SetValue(expectedCare.CareAction, env.ToolProductId);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultQuantity))!.SetValue(expectedCare.CareAction, 1.5m);
        await db.SaveChangesAsync();

        var reqFractionalDefault = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = expectedCare.ExpectedDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = null
        };

        var respFractional = await _client.PostAsJsonAsync("/api/care-tasks", reqFractionalDefault);
        Assert.That(respFractional.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Case C: Valid default material applies defaults and returns 201 Created
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultInputProductId))!.SetValue(expectedCare.CareAction, env.MaterialProductId);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultQuantity))!.SetValue(expectedCare.CareAction, 5m);
        await db.SaveChangesAsync();

        var reqValidDefault = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = expectedCare.ExpectedDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = null
        };

        var respValid = await _client.PostAsJsonAsync("/api/care-tasks", reqValidDefault);
        Assert.That(respValid.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var validBody = await respValid.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(validBody, Is.Not.Null);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskWithDefault = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == validBody!.Id);
            Assert.That(taskWithDefault.Resources, Has.Count.EqualTo(1));
            Assert.That(taskWithDefault.Resources.First().InventoryItemId, Is.EqualTo(env.MaterialItemId));
            Assert.That(taskWithDefault.Resources.First().PlannedQuantity, Is.EqualTo(5m));
        }

        // Case C2: Omitted plannedResources property in JSON falls back to expected care defaults
        var jsonOmitted = $$"""
        {
            "targetScope": "Zone",
            "targetZoneId": "{{env.ZoneId}}",
            "executionDate": "{{expectedCare.ExpectedDate:yyyy-MM-dd}}",
            "executionMethod": "Personal",
            "cropSeasonId": "{{env.CropSeasonId}}",
            "cropSeasonStageId": "{{env.CropSeasonStageId}}",
            "expectedCareId": "{{expectedCare.Id}}"
        }
        """;
        var contentOmitted = new StringContent(jsonOmitted, Encoding.UTF8, "application/json");
        var respOmitted = await _client.PostAsync("/api/care-tasks", contentOmitted);
        Assert.That(respOmitted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyOmitted = await respOmitted.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(bodyOmitted, Is.Not.Null);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskOmitted = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyOmitted!.Id);
            Assert.That(taskOmitted.Resources, Has.Count.EqualTo(1));
            Assert.That(taskOmitted.Resources.First().InventoryItemId, Is.EqualTo(env.MaterialItemId));
            Assert.That(taskOmitted.Resources.First().PlannedQuantity, Is.EqualTo(5m));
        }

        // Case D: PlannedResources = [] overrides baseline defaults with zero resources
        var reqEmpty = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = expectedCare.ExpectedDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = []
        };
        var respEmpty = await _client.PostAsJsonAsync("/api/care-tasks", reqEmpty);
        Assert.That(respEmpty.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyEmpty = await respEmpty.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(bodyEmpty, Is.Not.Null);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskEmpty = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyEmpty!.Id);
            Assert.That(taskEmpty.Resources, Is.Empty);
        }

        // Case E: Explicit PlannedResources overrides baseline defaults
        var reqExplicit = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = expectedCare.ExpectedDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 }]
        };
        var respExplicit = await _client.PostAsJsonAsync("/api/care-tasks", reqExplicit);
        Assert.That(respExplicit.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyExplicit = await respExplicit.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(bodyExplicit, Is.Not.Null);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskExplicit = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyExplicit!.Id);
            Assert.That(taskExplicit.Resources, Has.Count.EqualTo(1));
            Assert.That(taskExplicit.Resources.First().InventoryItemId, Is.EqualTo(env.ToolItemId));
        }

        // Case F: Unlinked create with PlannedResources = null creates task with zero resources
        var reqUnlinkedNull = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = null,
            PlannedResources = null
        };
        var respUnlinkedNull = await _client.PostAsJsonAsync("/api/care-tasks", reqUnlinkedNull);
        Assert.That(respUnlinkedNull.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyUnlinkedNull = await respUnlinkedNull.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskF = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyUnlinkedNull!.Id);
            Assert.That(taskF.Resources, Is.Empty, "Unlinked null PlannedResources must persist zero resources.");
        }

        // Case G: Unlinked create with PlannedResources = [] creates task with zero resources
        var reqUnlinkedEmpty = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = null,
            PlannedResources = []
        };
        var respUnlinkedEmpty = await _client.PostAsJsonAsync("/api/care-tasks", reqUnlinkedEmpty);
        Assert.That(respUnlinkedEmpty.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyUnlinkedEmpty = await respUnlinkedEmpty.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskG = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyUnlinkedEmpty!.Id);
            Assert.That(taskG.Resources, Is.Empty, "Unlinked empty PlannedResources must persist zero resources.");
        }

        // Case H: Unlinked create with explicit resources creates task with those resources
        var reqUnlinkedExplicit = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = null,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 }]
        };
        var respUnlinkedExplicit = await _client.PostAsJsonAsync("/api/care-tasks", reqUnlinkedExplicit);
        Assert.That(respUnlinkedExplicit.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyUnlinkedExplicit = await respUnlinkedExplicit.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskH = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyUnlinkedExplicit!.Id);
            Assert.That(taskH.Resources, Has.Count.EqualTo(1));
            Assert.That(taskH.Resources.First().InventoryItemId, Is.EqualTo(env.ToolItemId));
            Assert.That(taskH.Resources.First().PlannedQuantity, Is.EqualTo(1m));
            Assert.That(taskH.Resources.First().ReservedQuantity, Is.EqualTo(1m));
        }

        // Case I: Unlinked create with omitted PlannedResources in raw JSON creates task with zero resources
        var jsonUnlinkedOmitted = $$"""
        {
            "targetScope": "Zone",
            "targetZoneId": "{{env.ZoneId}}",
            "executionDate": "{{tomorrow:yyyy-MM-dd}}",
            "executionMethod": "Personal",
            "cropSeasonId": "{{env.CropSeasonId}}",
            "cropSeasonStageId": "{{env.CropSeasonStageId}}"
        }
        """;
        var contentUnlinkedOmitted = new StringContent(jsonUnlinkedOmitted, Encoding.UTF8, "application/json");
        var respUnlinkedOmitted = await _client.PostAsync("/api/care-tasks", contentUnlinkedOmitted);
        Assert.That(respUnlinkedOmitted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyUnlinkedOmitted = await respUnlinkedOmitted.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskI = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyUnlinkedOmitted!.Id);
            Assert.That(taskI.Resources, Is.Empty, "Unlinked omitted PlannedResources in raw JSON must persist zero resources.");
        }
    }


    // W2 - Cycle Interval Policy Oracles

    [Test]
    public async Task CreateRoutine_CycleAdjustments_InvalidIntervalBounds_Returns400()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var tomorrow = today.AddDays(1);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
            .SingleAsync(s => s.Id == env.CropSeasonId);
        var expectedCare = season.Stages.SelectMany(st => st.ExpectedCares)
            .First(ec => ec.CareAction?.Recurrence == CareActionRecurrence.Recurring);

        // Subcase A: newCycleIntervalDays = 0 -> 400 InvalidStructuralAdjustmentInterval
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction!.Id, "7 days", "0 days", "Invalid interval 0", today, newCycleIntervalDays: 0);
        await db.SaveChangesAsync();

        var reqZero = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id
        };
        var respZero = await _client.PostAsJsonAsync("/api/care-tasks", reqZero);
        Assert.That(respZero.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probZero = await respZero.Content.ReadAsStringAsync();
        Assert.That(probZero, Does.Contain(CareTaskErrors.InvalidStructuralAdjustmentInterval.Code));

        // Subcase B: newCycleIntervalDays = -1 -> 400 InvalidStructuralAdjustmentInterval
        var (secondToken, _, _, _, secondOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secondToken);
        var secondEnv = await SeedEnvironmentAsync(secondOwnerId);
        using var secondScope = _factory.Services.CreateScope();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var secondSeason = await secondDb.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
            .SingleAsync(s => s.Id == secondEnv.CropSeasonId);
        var secondExpectedCare = secondSeason.Stages.SelectMany(st => st.ExpectedCares)
            .First(ec => ec.CareAction?.Recurrence == CareActionRecurrence.Recurring);

        AddAdjustment(secondDb, secondSeason.CarePlan!, secondEnv.CropSeasonStageId, secondExpectedCare.CareAction!.Id, "7 days", "-1 days", "Negative interval", today, newCycleIntervalDays: -1);
        await secondDb.SaveChangesAsync();

        var reqNegative = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = secondEnv.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = secondEnv.CropSeasonId,
            CropSeasonStageId = secondEnv.CropSeasonStageId,
            ExpectedCareId = secondExpectedCare.Id
        };
        var respNegative = await _client.PostAsJsonAsync("/api/care-tasks", reqNegative);
        Assert.That(respNegative.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probNegative = await respNegative.Content.ReadAsStringAsync();
        Assert.That(probNegative, Does.Contain(CareTaskErrors.InvalidStructuralAdjustmentInterval.Code));
    }

    [Test]
    public async Task CreateRoutine_CycleAdjustments_AmbiguousTie_Returns400()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var tomorrow = today.AddDays(1);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
            .SingleAsync(s => s.Id == env.CropSeasonId);
        var expectedCare = season.Stages.SelectMany(st => st.ExpectedCares)
            .First(ec => ec.CareAction?.Recurrence == CareActionRecurrence.Recurring);

        // Two positive adjustments on the same winning effective date without any <= 0 adjustments
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction!.Id, "7 days", "14 days", "Adjustment A", today, newCycleIntervalDays: 14);
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction.Id, "7 days", "21 days", "Adjustment B", today, newCycleIntervalDays: 21);
        await db.SaveChangesAsync();

        var req = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id
        };

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", req);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await resp.Content.ReadAsStringAsync();
        Assert.That(problem, Does.Contain(CareTaskErrors.AmbiguousCarePlanAdjustment.Code));
    }

    [Test]
    public async Task CreateRoutine_CycleAdjustments_StructuralPreserved_14Then7ThenText()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var tomorrow = today.AddDays(1);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
            .SingleAsync(s => s.Id == env.CropSeasonId);
        var expectedCare = season.Stages.SelectMany(st => st.ExpectedCares)
            .First(ec => ec.CareAction?.Recurrence == CareActionRecurrence.Recurring);

        // Structural 14 at today - 10, structural 7 at today - 5, text-only (null interval) at today
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction!.Id, "7 days", "14 days", "Step 1", today.AddDays(-10), newCycleIntervalDays: 14);
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction.Id, "14 days", "7 days", "Step 2", today.AddDays(-5), newCycleIntervalDays: 7);
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction.Id, "7 days", "7 days", "Step 3 text only", today, newCycleIntervalDays: null);
        await db.SaveChangesAsync();

        var req = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id
        };

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", req);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var body = await resp.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var created = await verifyDb.CareTasks.SingleAsync(t => t.Id == body!.Id);
        Assert.That(created.CycleIntervalDays, Is.EqualTo(7), "Structural adjustment of 7 days must be preserved when followed by text-only adjustment.");
    }

    [Test]
    public async Task CreateRoutine_CycleAdjustments_AllText_FallsBackToBaseline()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var tomorrow = today.AddDays(1);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
            .SingleAsync(s => s.Id == env.CropSeasonId);
        var expectedCare = season.Stages.SelectMany(st => st.ExpectedCares)
            .First(ec => ec.CareAction?.Recurrence == CareActionRecurrence.Recurring);

        typeof(CareAction).GetProperty(nameof(CareAction.CycleIntervalDays))!.SetValue(expectedCare.CareAction, 14);
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction!.Id, "14 days", "14 days", "Text-only notes", today, newCycleIntervalDays: null);
        await db.SaveChangesAsync();

        var req = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id
        };

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", req);
        var diagnostics = resp.StatusCode == HttpStatusCode.InternalServerError
            ? await _testFactory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(resp)
            : null;
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created), diagnostics);
        var body = await resp.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var created = await verifyDb.CareTasks.SingleAsync(t => t.Id == body!.Id);
        Assert.That(created.CycleIntervalDays, Is.EqualTo(14), "When all adjustments are text-only, snapshot must fall back to baseline CareAction interval.");
    }

    [Test]
    public async Task CreateRoutine_CycleAdjustments_FutureAdjustment_Ignored()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var executionDate = today.AddDays(10);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
            .SingleAsync(s => s.Id == env.CropSeasonId);
        var expectedCare = season.Stages.SelectMany(st => st.ExpectedCares)
            .First(ec => ec.CareAction?.Recurrence == CareActionRecurrence.Recurring);

        typeof(CareAction).GetProperty(nameof(CareAction.CycleIntervalDays))!.SetValue(expectedCare.CareAction, 7);
        AddAdjustment(db, season.CarePlan!, env.CropSeasonStageId, expectedCare.CareAction!.Id, "7 days", "21 days", "Future adjustment", today.AddDays(5), newCycleIntervalDays: 21);
        expectedCare.UpdateDate(executionDate, expectedCare.CareAction.AllowedToleranceDays);
        await db.SaveChangesAsync();
        await _factory.Services.OpenDueWindowAsync(expectedCare.Id, executionDate, executionDate);

        var req = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = executionDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id
        };

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", req);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var body = await resp.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var created = await verifyDb.CareTasks.SingleAsync(t => t.Id == body!.Id);
        Assert.That(created.CycleIntervalDays, Is.EqualTo(7), "Future adjustments must not apply when creation as-of date precedes EffectiveDate.");
    }

    [Test]
    public async Task CreateRoutine_CycleAdjustments_OneTimeOrUnlinked_SnapshotIsNull()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        // Case 1: Unlinked task persists null CycleIntervalDays
        var reqUnlinked = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = null
        };
        var respUnlinked = await _client.PostAsJsonAsync("/api/care-tasks", reqUnlinked);
        Assert.That(respUnlinked.StatusCode, Is.EqualTo(HttpStatusCode.Created), () =>
            string.Join(Environment.NewLine, _requestLogs.Events
                .Where(log => log.Exception is not null && log.Properties.ContainsKey("RequestName"))
                .Select(log => log.Exception)));
        var bodyUnlinked = await respUnlinked.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
        Assert.That(bodyUnlinked, Is.Not.Null);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskUnlinked = await verifyDb.CareTasks.SingleAsync(t => t.Id == bodyUnlinked!.Id);
            Assert.That(taskUnlinked.CycleIntervalDays, Is.Null, "Unlinked tasks must persist null CycleIntervalDays.");
        }

        // Case 2: OneTime care action task persists null CycleIntervalDays
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares).ThenInclude(ec => ec.CareAction)
                .SingleAsync(s => s.Id == env.CropSeasonId);
            var oneTimeExpectedCare = season.Stages
                .SelectMany(st => st.ExpectedCares)
                .First(ec => ec.CareAction!.Recurrence == CareActionRecurrence.OneTime);
            await _factory.Services.OpenDueWindowAsync(oneTimeExpectedCare.Id, tomorrow, tomorrow);

            var reqOneTime = new CreateRoutineCareTaskRequest
            {
                TargetScope = CareTaskTargetScope.Zone,
                TargetZoneId = env.ZoneId,
                ExecutionDate = tomorrow,
                ExecutionMethod = CareTaskExecutionMethod.Personal,
                CropSeasonId = env.CropSeasonId,
                CropSeasonStageId = env.CropSeasonStageId,
                ExpectedCareId = oneTimeExpectedCare.Id
            };
            var respOneTime = await _client.PostAsJsonAsync("/api/care-tasks", reqOneTime);
            Assert.That(respOneTime.StatusCode, Is.EqualTo(HttpStatusCode.Created), await respOneTime.Content.ReadAsStringAsync());
            var bodyOneTime = await respOneTime.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions);
            Assert.That(bodyOneTime, Is.Not.Null);

            var taskOneTime = await db.CareTasks.SingleAsync(t => t.Id == bodyOneTime!.Id);
            Assert.That(taskOneTime.CycleIntervalDays, Is.Null, "OneTime care action tasks must snapshot null CycleIntervalDays.");
        }
    }


    // W3 - Details, Notes, Terminal States Lock & Zero Mutations
}
