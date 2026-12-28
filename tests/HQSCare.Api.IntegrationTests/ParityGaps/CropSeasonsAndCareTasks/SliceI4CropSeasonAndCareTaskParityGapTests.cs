using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

[TestFixture]
public sealed partial class SliceI4CropSeasonAndCareTaskParityGapTests
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly GeometryFactory _geometryFactory =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    private static readonly string[] _cropSeasonRequiredGuidFields =
    [
        "memberOrchardId",
        "zoneId",
        "varietyId",
        "currentLifecycleStageId",
        "baselineLifecycleId",
        "initialSeasonalStageId"
    ];

    private static readonly string[] _cropSeasonRequiredGuidCodes =
    [
        "CropSeason.MemberOrchardId.Required",
        "CropSeason.ZoneId.Required",
        "CropSeason.VarietyId.Required",
        "CropSeason.CurrentLifecycleStageId.Required",
        "CropSeason.BaselineLifecycleId.Required",
        "CropSeason.InitialSeasonalStageId.Required"
    ];

    private static readonly string[] _cropSeasonInvalidStatusValues =
    [
        "NotAStatus",
        "999",
        "1"
    ];

    private static readonly string[] _emptyStageWarnings =
    [
        "Initial seasonal stage contains no care actions."
    ];

    private static readonly byte[] _staleTokenBytes9 = [9, 9, 9, 9, 9, 9, 9, 9];
    private static readonly byte[] _staleTokenBytes8 = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly byte[] _dummyTokenBytes = [1, 2, 3, 4, 5, 6, 7, 8];

    private static readonly int[] _invalidPageNumbers = [0, -1];
    private static readonly int[] _invalidPageSizes = [0, -5, 101];

    private static readonly string[] _careTaskOperations =
    [
        "CareTasks_GetPaged",
        "CareTasks_GetById",
        "CareTasks_CreateRoutine",
        "CareTasks_UpdateDetails",
        "CareTasks_UpdateNotes",
        "CareTasks_Reschedule",
        "CareTasks_Cancel"
    ];

    private static readonly string[] _cropSeasonOperations =
    [
        "CropSeasons_Create",
        "CropSeasons_ApplyCarePlan",
        "CropSeasons_GetById",
        "CropSeasons_GetPaged"
    ];

    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _sqlFactory = null!;
    private SliceI4SqlAndFaultInterceptor _interceptor = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _interceptor = new SliceI4SqlAndFaultInterceptor();
        _factory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"w2b-i4-{Guid.NewGuid().ToString("N")[..8]}",
            permitLimit: 10000);
        _sqlFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_interceptor);
            });
        });
    }

    [SetUp]
    public void SetUp()
    {
        _interceptor.Reset();
        _client = _sqlFactory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _interceptor.Reset();
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _sqlFactory.Dispose();
        _factory.Dispose();
    }

    // Crop-Season-Management Parity Gaps (20 cases)

    [GeneratedRegex(@"^\s*(?:INSERT\s+INTO|UPDATE\s+|DELETE\s+FROM|MERGE\s+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex SqlWritePattern();

    private static CreateCropSeasonCommand BuildCreateCommand(SliceI4Env env, string seasonName = "Parity Crop Season") =>
        new(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.LifecycleStageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.InitialSeasonalStageId,
            SeasonName: seasonName,
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: new DateOnly(2027, 5, 15));

    private Task<HttpResponseMessage> PostCreateCropSeasonAsync(SliceI4Env env, string seasonName = "Parity Crop Season") =>
        _client.PostAsJsonAsync("/api/crop-seasons", BuildCreateCommand(env, seasonName));

    private async Task<(string Token, Guid OwnerId, SliceI4Env Env)> CreateOwnedEnvironmentAsync(
        int toolStock = 5,
        decimal materialStock = 20m,
        bool seedActivePlant = true,
        bool endPlant = false,
        bool seedSeason = false,
        bool applyCarePlan = false,
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        bool includeCareActions = true,
        bool includeOneTimeAction = true,
        bool includeEmptyLifecycleStage = false,
        bool seedSecondPlantInZone = false)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(
            ownerId,
            toolStock,
            materialStock,
            seedActivePlant,
            endPlant,
            seedSeason,
            applyCarePlan,
            startDate,
            endDate,
            includeCareActions,
            includeOneTimeAction,
            includeEmptyLifecycleStage,
            seedSecondPlantInZone);
        return (token, ownerId, env);
    }

    private Task<SliceI4Env> SeedEnvironmentAsync(
        Guid ownerId,
        int toolStock = 5,
        decimal materialStock = 20m,
        bool seedActivePlant = true,
        bool endPlant = false,
        bool seedSeason = false,
        bool applyCarePlan = false,
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        bool includeCareActions = true,
        bool includeOneTimeAction = true,
        bool includeEmptyLifecycleStage = false,
        bool seedSecondPlantInZone = false) =>
        SeedEnvironmentAsync(
            _factory,
            ownerId,
            toolStock,
            materialStock,
            seedActivePlant,
            endPlant,
            seedSeason,
            applyCarePlan,
            startDate,
            endDate,
            includeCareActions,
            includeOneTimeAction,
            includeEmptyLifecycleStage,
            seedSecondPlantInZone);

    private async Task SetRecurringOccurrenceWindowAsync(SliceI4Env env, DateOnly dueDate, int toleranceDays = 0)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedCare = await db.ExpectedCares.SingleAsync(care => care.Id == env.RecurringExpectedCareId);
        expectedCare.UpdateDate(dueDate, toleranceDays);
        await db.SaveChangesAsync();
    }

    private static async Task<SliceI4Env> SeedEnvironmentAsync(
        CustomWebApplicationFactory factory,
        Guid ownerId,
        int toolStock = 5,
        decimal materialStock = 20m,
        bool seedActivePlant = true,
        bool endPlant = false,
        bool seedSeason = false,
        bool applyCarePlan = false,
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        bool includeCareActions = true,
        bool includeOneTimeAction = true,
        bool includeEmptyLifecycleStage = false,
        bool seedSecondPlantInZone = false)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var seasonStart = startDate ?? new DateOnly(2026, 11, 15);
        DateOnly? seasonEnd = endDate.HasValue
            ? endDate
            : (startDate.HasValue ? null : new DateOnly(2027, 5, 15));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tp = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var vnToday = tp.GetVietnamToday();
        var now = tp.GetUtcNow();

        var orchard = MemberOrchard.Create($"Orchard {suffix}", "An Giang", 5m, "0912345678", ownerId);
        var zone1 = Zone.Create(orchard.Id, "Zone North", _geometryFactory.CreatePolygon(
            [new Coordinate(106.0, 10.0), new Coordinate(106.01, 10.0), new Coordinate(106.01, 10.01), new Coordinate(106.0, 10.01), new Coordinate(106.0, 10.0)]));
        var zone2 = Zone.Create(orchard.Id, "Zone South", _geometryFactory.CreatePolygon(
            [new Coordinate(106.02, 10.02), new Coordinate(106.03, 10.02), new Coordinate(106.03, 10.03), new Coordinate(106.02, 10.03), new Coordinate(106.02, 10.02)]));
        var row = PlantingRow.Create(zone1.Id, "Row A",
            _geometryFactory.CreateLineString([new Coordinate(106.001, 10.001), new Coordinate(106.005, 10.005)]));
        var pos1 = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.002, 10.002)));

        var fruit = FruitType.Create($"Mango {suffix}");
        var variety1 = Variety.Create(fruit.Id, $"Cat Chu {suffix}");
        var variety2 = Variety.Create(fruit.Id, $"Pomelo {suffix}");

        var unitPiece = Unit.Create($"PC_{suffix}", "Piece");
        var unitKg = Unit.Create($"KG_{suffix}", "Kilogram");
        var toolItem = InventoryItem.CreateReusableTool(orchard.Id, $"ToolSprayer {suffix}", unitPiece.Id).Value;
        if (toolStock > 0)
        {
            toolItem.RecordToolPurchase(toolStock, 100000m, now);
        }

        var matProduct = InputProduct.Create($"MaterialFertilizer {suffix}", "Fertilizer", "Bao");
        var matItem = InventoryItem.CreateConsumableMaterial(orchard.Id, $"MaterialFertilizer {suffix}", unitKg.Id, inputProductId: matProduct.Id).Value;
        if (materialStock > 0m)
        {
            matItem.RecordStockReceipt(materialStock, 50000m, now);
        }

        var lifecycle = await BuildDeliveredProtocolAsync(db, factory, variety1.Id, orchard.Id, now);
        var lcStage = lifecycle.AddLifecycleStage(1, "Fruiting", "Standard care").Value;
        var ss1 = lcStage.AddSeasonalStage(1, "Flowering").Value;
        var ss2 = lcStage.AddSeasonalStage(2, "Ripening").Value;

        Guid recurringActionId = Guid.Empty;
        Guid oneTimeActionId = Guid.Empty;
        if (includeCareActions)
        {
            var recAction = ss1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null, "Water well").Value;
            recurringActionId = recAction.Id;
            if (includeOneTimeAction)
            {
                var otAction = ss1.AddCareAction("Fertilizing", CareActionRecurrence.OneTime, null, "Pre-bloom", "Apply NPK",
                    matProduct.Id, 5m, matProduct).Value;
                oneTimeActionId = otAction.Id;
            }
        }

        Guid? emptyLifecycleStageId = null;
        if (includeEmptyLifecycleStage)
        {
            emptyLifecycleStageId = lifecycle.AddLifecycleStage(2, "Empty Stage").Value.Id;
        }

        db.InputProducts.Add(matProduct);
        await db.AddRangeAsync(orchard, zone1, zone2, row, pos1, fruit, variety1, variety2);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{suffix}".ToUpperInvariant();
        db.Entry(zone1).Property<string>("ZoneCode").CurrentValue = $"ZN_{suffix}".ToUpperInvariant();
        db.Entry(zone2).Property<string>("ZoneCode").CurrentValue = $"ZS_{suffix}".ToUpperInvariant();
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"RW_{suffix}".ToUpperInvariant();
        db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}");
        db.Entry(variety1).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V1_{suffix}");
        db.Entry(variety2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V2_{suffix}");
#endif
        await db.Units.AddRangeAsync(unitPiece, unitKg);
        await db.InventoryItems.AddRangeAsync(toolItem, matItem);
        db.VarietyLifecycles.Add(lifecycle);

        Guid plant1Id = Guid.Empty;
        if (seedActivePlant)
        {
            var p1 = Plant.Create(pos1.Id, variety1.Id, vnToday.AddDays(-10), vnToday).Value;
            if (endPlant)
            {
                p1.EndPlant(PlantLifecycleStatus.Ended, vnToday, "Ended in test setup", vnToday);
            }

            db.Plants.Add(p1);
            plant1Id = p1.Id;
        }

        Guid? plant2Id = null;
        if (seedSecondPlantInZone)
        {
            var pos2 = PlantPosition.Create(row.Id, 2, _geometryFactory.CreatePoint(new Coordinate(106.004, 10.004)));
            var p2 = Plant.Create(pos2.Id, variety1.Id, vnToday.AddDays(-10), vnToday).Value;
            db.PlantPositions.Add(pos2);
            db.Plants.Add(p2);
            plant2Id = p2.Id;
        }

        Guid seasonId = Guid.Empty;
        Guid activeStageId = Guid.Empty;
        Guid? recurringExpectedCareId = null;
        Guid? oneTimeExpectedCareId = null;
        CropSeason? createdSeason = null;

        if (seedSeason)
        {
            createdSeason = CropSeason.Create(zone1.Id, variety1.Id, lcStage.Id, lifecycle.Id, ss1.Id,
                $"Season {suffix}", seasonStart, seasonEnd, lifecycle, zone1).Value;

            if (applyCarePlan)
            {
                Dictionary<Guid, DateOnly>? otd = includeCareActions && includeOneTimeAction
                    ? new Dictionary<Guid, DateOnly> { [oneTimeActionId] = seasonStart.AddDays(5) }
                    : null;
                var planResult = createdSeason.ApplyCarePlan(vnToday, otd);
                Assert.That(planResult.IsSuccess, Is.True, () => $"ApplyCarePlan setup failed: {planResult.Error.Code}");
                db.SeasonalCarePlans.Add(planResult.Value);
                await db.CropSeasonStages.AddRangeAsync(createdSeason.Stages);

                var activeStage = createdSeason.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
                activeStageId = activeStage.Id;
                recurringExpectedCareId = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == recurringActionId)?.Id;
                oneTimeExpectedCareId = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == oneTimeActionId)?.Id;
            }

            db.CropSeasons.Add(createdSeason);
            seasonId = createdSeason.Id;
        }

        await db.SaveChangesAsync();

        string? rowVersion = createdSeason is not null ? Convert.ToBase64String(createdSeason.RowVersion) : null;

        return new SliceI4Env(
            orchard.Id,
            zone1.Id,
            zone2.Id,
            row.Id,
            plant1Id,
            plant2Id,
            variety1.Id,
            variety2.Id,
            lifecycle.Id,
            lcStage.Id,
            ss1.Id,
            ss2.Id,
            recurringActionId,
            oneTimeActionId,
            toolItem.Id,
            matItem.Id,
            seasonId,
            activeStageId,
            recurringExpectedCareId,
            oneTimeExpectedCareId,
            rowVersion,
            emptyLifecycleStageId,
            ownerId);
    }

    private static async Task<VarietyLifecycle> BuildDeliveredProtocolAsync(
        ApplicationDbContext db, CustomWebApplicationFactory factory, Guid varietyId, Guid orchardId, DateTimeOffset now)
    {
        var approver = await db.Users.Where(user => user.Username == factory.SeedAdminUsername
                && user.Role == Roles.CooperativeRepresentative)
            .Select(user => user.Id).SingleAsync();
        var protocol = VarietyLifecycle.CreatePublished(varietyId, "VG-PARITY", "Crop season parity protocol",
            new DateOnly(2026, 1, 1), now.ToVietnamDate(), approver, "Cooperative Representative",
            "Agronomist", "CERT-PARITY", now);
        Assert.That(protocol.IsSuccess, Is.True, () => protocol.Error.Code);
        db.ProtocolAdoptions.Add(ProtocolAdoption.Create(protocol.Value.Id, orchardId, now));
        return protocol.Value;
    }

    private Task<Guid> SeedRoutineTaskAsync(
        SliceI4Env env,
        CareTaskTargetScope scopeType,
        DateOnly executionDate,
        CareTaskStatus targetStatus = CareTaskStatus.Scheduled,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        decimal toolQuantity = 0m,
        decimal materialQuantity = 0m,
        Guid? expectedCareId = null,
        int? cycleIntervalDays = null,
        bool activateInvitation = false,
        string? notes = null,
        Guid? cropSeasonId = null,
        Guid? cropSeasonStageId = null) =>
        SeedRoutineTaskAsync(
            _factory,
            env,
            scopeType,
            executionDate,
            targetStatus,
            executionMethod,
            toolQuantity,
            materialQuantity,
            expectedCareId,
            cycleIntervalDays,
            activateInvitation,
            notes,
            cropSeasonId,
            cropSeasonStageId);

    private static async Task<Guid> SeedRoutineTaskAsync(
        CustomWebApplicationFactory factory,
        SliceI4Env env,
        CareTaskTargetScope scopeType,
        DateOnly executionDate,
        CareTaskStatus targetStatus = CareTaskStatus.Scheduled,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        decimal toolQuantity = 0m,
        decimal materialQuantity = 0m,
        Guid? expectedCareId = null,
        int? cycleIntervalDays = null,
        bool activateInvitation = false,
        string? notes = null,
        Guid? cropSeasonId = null,
        Guid? cropSeasonStageId = null)
    {
        var seasonTargetId = cropSeasonId ?? env.CropSeasonId;
        var stageTargetId = cropSeasonStageId ?? env.CropSeasonStageId;

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tp = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var now = tp.GetUtcNow();

        var season = await db.CropSeasons.Include(s => s.Zone).Include(s => s.Stages).SingleAsync(s => s.Id == seasonTargetId);
        var stage = season.Stages.Single(s => s.Id == stageTargetId);
        var expectedCare = expectedCareId.HasValue
            ? await db.ExpectedCares.SingleAsync(ec => ec.Id == expectedCareId.Value)
            : null;

        Zone? zone = scopeType is CareTaskTargetScope.Zone or CareTaskTargetScope.SpecificPlants or CareTaskTargetScope.Row
            ? await db.Zones.SingleAsync(z => z.Id == env.ZoneId)
            : null;
        PlantingRow? row = scopeType == CareTaskTargetScope.Row
            ? await db.PlantingRows.SingleAsync(r => r.Id == env.RowId)
            : null;
        Plant? plant = scopeType == CareTaskTargetScope.Plant
            ? await db.Plants.Include(p => p.PlantPosition).ThenInclude(pp => pp!.PlantingRow).ThenInclude(pr => pr!.Zone)
                .SingleAsync(p => p.Id == env.PlantId)
            : null;
        List<Plant>? specificPlants = scopeType == CareTaskTargetScope.SpecificPlants
            ? await db.Plants.Include(p => p.PlantPosition).ThenInclude(pp => pp!.PlantingRow).ThenInclude(pr => pr!.Zone)
                .Where(p => p.Id == env.PlantId || (env.SecondPlantId.HasValue && p.Id == env.SecondPlantId.Value))
                .ToListAsync()
            : null;

        var createResult = expectedCare.WithDueWindowOn(executionDate, () => CareTask.CreateRoutine(
            env.OrchardId,
            season.Id,
            stage.Id,
            scopeType,
            executionDate,
            executionMethod,
            season,
            stage,
            expectedCareId,
            expectedCare,
            targetZoneId: scopeType is CareTaskTargetScope.Zone or CareTaskTargetScope.SpecificPlants ? env.ZoneId : null,
            targetZone: scopeType is CareTaskTargetScope.Zone or CareTaskTargetScope.SpecificPlants ? zone : null,
            targetRowId: scopeType == CareTaskTargetScope.Row ? env.RowId : null,
            targetRow: row,
            targetRowZone: scopeType == CareTaskTargetScope.Row ? zone : null,
            targetPlantId: scopeType == CareTaskTargetScope.Plant ? env.PlantId : null,
            targetPlant: plant,
            specificPlants: specificPlants,
            workInstructions: "Standard seeded instructions",
            notes: notes,
            cycleIntervalDays: cycleIntervalDays));

        Assert.That(createResult.IsSuccess, Is.True, () => $"SeedRoutineTask failed: {createResult.Error.Code}");
        var task = createResult.Value;

        if (toolQuantity > 0m)
        {
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            Assert.That(task.AddPlannedResource(tool, toolQuantity, now).IsSuccess, Is.True);
        }

        if (materialQuantity > 0m)
        {
            var mat = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            Assert.That(task.AddPlannedResource(mat, materialQuantity, now).IsSuccess, Is.True);
        }

        switch (targetStatus)
        {
            case CareTaskStatus.InProgress:
                Assert.That(task.Start(now).IsSuccess, Is.True);
                break;
            case CareTaskStatus.Completed:
                Assert.That(task.Start(now).IsSuccess, Is.True);
                Assert.That(task.ReportCompletion(now, [Guid.NewGuid()], "Done").IsSuccess, Is.True);
                break;
            case CareTaskStatus.Verified:
                Assert.That(task.Start(now).IsSuccess, Is.True);
                Assert.That(task.ReportCompletion(now, [Guid.NewGuid()], "Done").IsSuccess, Is.True);
                Assert.That(task.Verify(env.OwnerId, env.OwnerId, now).IsSuccess, Is.True);
                break;
            case CareTaskStatus.Cancelled:
                Assert.That(task.Cancel("Seeded cancelled", now).IsSuccess, Is.True);
                break;
        }

        if (activateInvitation)
        {
            Assert.That(task.ActivateInvitation($"hash_{Guid.NewGuid():N}", "protected_tok").IsSuccess, Is.True);
        }

        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        return task.Id;
    }

    private static void AddAdjustment(
        ApplicationDbContext db,
        SeasonalCarePlan plan,
        Guid targetCropSeasonStageId,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays)
    {
        var method = typeof(SeasonalCarePlan).GetMethod(
            "AddAdjustment",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var adjustment = (CarePlanAdjustment)method!.Invoke(
            plan, [careActionId, originalRule, adjustedRule, reason, effectiveDate, newCycleIntervalDays, null])!;
        var assignStageMethod = typeof(CarePlanAdjustment).GetMethod(
            "AssignLegacyTargetStage",
            BindingFlags.Instance | BindingFlags.NonPublic);
        assignStageMethod!.Invoke(adjustment, [targetCropSeasonStageId]);
        db.CarePlanAdjustments.Add(adjustment);
    }

    private static Task<HttpResponseMessage> PostRawJsonAsync(
        HttpClient client,
        string url,
        string rawJson,
        HttpMethod? method = null)
    {
        var request = new HttpRequestMessage(method ?? HttpMethod.Post, url)
        {
            Content = new StringContent(rawJson, Encoding.UTF8, "application/json")
        };
        return client.SendAsync(request);
    }

    private static async Task AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), body);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"), body);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)expectedStatus));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode), body);
            Assert.That(root.TryGetProperty("traceId", out var traceProp), Is.True);
            Assert.That(traceProp.GetString(), Is.Not.Null.And.Not.Empty);
        });
    }

    private static async Task AssertValidationProblemAsync(
        HttpResponseMessage response,
        string expectedField,
        string expectedCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), body);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"), body);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"), body);
            Assert.That(root.GetProperty("errors").TryGetProperty("command", out _), Is.False);
            Assert.That(root.GetProperty("errors").TryGetProperty("request", out _), Is.False);
            var items = root.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(items.Any(e =>
                e.GetProperty("field").GetString() == expectedField &&
                e.GetProperty("code").GetString() == expectedCode), Is.True,
                $"Expected ({expectedField}, {expectedCode}) in {body}");
        });
    }

    private static async Task AssertModelBindingTypeMismatchAsync(HttpResponseMessage response, string expectedField)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), body);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"), body);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"), body);
            Assert.That(root.GetProperty("errors").TryGetProperty("command", out _), Is.False);
            Assert.That(root.GetProperty("errors").TryGetProperty("request", out _), Is.False);
            var items = root.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(items.Any(e => e.GetProperty("field").GetString() is "command" or "request"), Is.False);
            var match = items.FirstOrDefault(e => e.GetProperty("field").GetString() == expectedField);
            Assert.That(match.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), body);
            Assert.That(match.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInputType"), body);
            Assert.That(match.GetProperty("message").GetString(), Is.EqualTo("The value has an invalid type."), body);
        });
    }

    private static async Task AssertRowVersionRequiredAndInvalidAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), body);
            using var doc = JsonDocument.Parse(body);
            var items = doc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(items.Any(e =>
                e.GetProperty("field").GetString() == "rowVersion" &&
                e.GetProperty("code").GetString() == "CareTask.RowVersion.Required"), Is.True, body);
            Assert.That(items.Any(e =>
                e.GetProperty("field").GetString() == "rowVersion" &&
                e.GetProperty("code").GetString() == "CareTask.RowVersion.Invalid"), Is.True, body);
        });
    }

    private static Dictionary<string, JsonElement> CollectOperationsById(JsonElement paths)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var pathProp in paths.EnumerateObject())
        {
            foreach (var methodProp in pathProp.Value.EnumerateObject())
            {
                if (methodProp.Value.ValueKind == JsonValueKind.Object &&
                    methodProp.Value.TryGetProperty("operationId", out var opIdProp) &&
                    opIdProp.GetString() is { } opId)
                {
                    result[opId] = methodProp.Value;
                }
            }
        }

        return result;
    }

    private static void AssertErrorResponsesUseProblemJson(JsonElement operation)
    {
        var responses = operation.GetProperty("responses");
        foreach (var respProp in responses.EnumerateObject())
        {
            if (respProp.Name.StartsWith('4') || respProp.Name.StartsWith('5'))
            {
                var content = respProp.Value.GetProperty("content");
                Assert.That(content.TryGetProperty("application/problem+json", out var problemMedia), Is.True,
                    $"Status {respProp.Name} must declare application/problem+json");
                Assert.That(problemMedia.GetProperty("schema").GetProperty("$ref").GetString(),
                    Is.EqualTo("#/components/schemas/ProblemDetails"));
            }
        }
    }

    private static CustomWebApplicationFactory CreateIsolatedClockBaseFactory(SettableTimeProvider clock) =>
        new(
            redisKeyPrefix: $"w2b-i4-clk-{Guid.NewGuid().ToString("N")[..8]}",
            permitLimit: 10000,
            timeProvider: clock);

    private static WebApplicationFactory<Program> CreateIsolatedClockHostFactory(
        CustomWebApplicationFactory baseFactory,
        SettableTimeProvider clock) =>
        baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = clock.GetUtcNow().UtcDateTime;
                        return (!notBefore.HasValue || notBefore.Value <= now.AddMinutes(5))
                            && (!expires.HasValue || expires.Value >= now.AddMinutes(-5));
                    };
                });
            });
        });

    private WebApplicationFactory<Program> CreateBarrierFactory(RequestRaceBarrier barrier, bool beforeTransaction = false) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(sp =>
                    new RaceBarrierInterceptor(sp.GetRequiredService<IHttpContextAccessor>(), barrier, beforeTransaction));
            });
        });

    private static HttpClient CreateRaceClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client.DefaultRequestHeaders.Add(RequestRaceBarrier.RequestHeader, "1");
        return client;
    }

    private sealed record SliceI4Env(
        Guid OrchardId,
        Guid ZoneId,
        Guid SecondaryZoneId,
        Guid RowId,
        Guid PlantId,
        Guid? SecondPlantId,
        Guid VarietyId,
        Guid SecondaryVarietyId,
        Guid LifecycleId,
        Guid LifecycleStageId,
        Guid InitialSeasonalStageId,
        Guid SecondSeasonalStageId,
        Guid RecurringActionId,
        Guid OneTimeActionId,
        Guid ToolItemId,
        Guid MaterialItemId,
        Guid CropSeasonId,
        Guid CropSeasonStageId,
        Guid? RecurringExpectedCareId,
        Guid? OneTimeExpectedCareId,
        string? CropSeasonRowVersion,
        Guid? EmptyLifecycleStageId,
        Guid OwnerId);

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private long _utcTicks = initialUtcNow.UtcTicks;

        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

        public void SetUtcNow(DateTimeOffset utcNow) => Interlocked.Exchange(ref _utcTicks, utcNow.UtcTicks);
    }

    private sealed class RequestRaceBarrier
    {
        public const string RequestHeader = "X-HQSCare-Test-Race";

        private static readonly TimeSpan _arrivalTimeout = TimeSpan.FromSeconds(10);

        private readonly object _gate = new();
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Task? _release;
        private long _firstArrivalTimestamp;
        private int _arrivals;

        public Task ArriveAsync(HttpContext? context, CancellationToken cancellationToken)
        {
            if (context is null || !context.Request.Headers.ContainsKey(RequestHeader) || !context.Items.TryAdd(this, true))
            {
                return Task.CompletedTask;
            }

            Task release;
            lock (_gate)
            {
                if (_release is null)
                {
                    _firstArrivalTimestamp = TimeProvider.System.GetTimestamp();
                    _release = _bothArrived.Task.WaitAsync(_arrivalTimeout, CancellationToken.None);
                }

                // A late peer must not release the barrier even if the timeout callback is delayed.
                if (++_arrivals == 2 && TimeProvider.System.GetElapsedTime(_firstArrivalTimestamp) < _arrivalTimeout)
                {
                    _bothArrived.TrySetResult();
                }

                release = _release;
            }

            return release.WaitAsync(cancellationToken);
        }

        public void AssertBothArrived()
        {
            int arrivals;
            bool released;
            lock (_gate)
            {
                arrivals = _arrivals;
                released = _release?.IsCompletedSuccessfully == true;
            }

            Assert.That(arrivals == 2 && released, Is.True,
                $"Both HTTP requests must reach the race barrier within 10 seconds. Observed {arrivals} arrivals.");
        }
    }

    private sealed class RaceBarrierInterceptor(
        IHttpContextAccessor httpContextAccessor,
        RequestRaceBarrier barrier,
        bool beforeTransaction) : SaveChangesInterceptor, IDbTransactionInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!beforeTransaction)
            {
                await barrier.ArriveAsync(httpContextAccessor.HttpContext, cancellationToken);
            }

            return result;
        }

        public async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            if (beforeTransaction)
            {
                await barrier.ArriveAsync(httpContextAccessor.HttpContext, cancellationToken);
            }

            return result;
        }
    }

    private sealed record SqlCaptureResult(
        HttpResponseMessage Response,
        IReadOnlyList<string> ReadCommands,
        IReadOnlyList<string> WriteCommands);

    private sealed record SqlActionCaptureResult(
        IReadOnlyList<string> ReadCommands,
        IReadOnlyList<string> WriteCommands);

    private sealed class SliceI4SqlAndFaultInterceptor : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private readonly ConcurrentQueue<string> _reads = new();
        private readonly ConcurrentQueue<string> _writes = new();
        private int _capturing;
        private int _armFault;
        private int _faultHitCount;

        public int PrecommitFaultHitCount => Volatile.Read(ref _faultHitCount);

        public void Reset()
        {
            Volatile.Write(ref _capturing, 0);
            Volatile.Write(ref _armFault, 0);
            Volatile.Write(ref _faultHitCount, 0);
            while (_reads.TryDequeue(out _))
            {
            }

            while (_writes.TryDequeue(out _))
            {
            }
        }

        public void ArmNextCommitFault() => Interlocked.Exchange(ref _armFault, 1);

        public async Task<SqlCaptureResult> CaptureSqlAsync(Func<Task<HttpResponseMessage>> action)
        {
            while (_reads.TryDequeue(out _))
            {
            }

            while (_writes.TryDequeue(out _))
            {
            }

            Interlocked.Exchange(ref _capturing, 1);
            try
            {
                var response = await action();
                return new SqlCaptureResult(response, [.. _reads], [.. _writes]);
            }
            finally
            {
                Interlocked.Exchange(ref _capturing, 0);
            }
        }

        public async Task<SqlActionCaptureResult> CaptureActionSqlAsync(Func<Task> action)
        {
            while (_reads.TryDequeue(out _))
            {
            }

            while (_writes.TryDequeue(out _))
            {
            }

            Interlocked.Exchange(ref _capturing, 1);
            try
            {
                await action();
                return new SqlActionCaptureResult([.. _reads], [.. _writes]);
            }
            finally
            {
                Interlocked.Exchange(ref _capturing, 0);
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            RecordSql(command.CommandText, isNonQuery: false);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            RecordSql(command.CommandText, isNonQuery: false);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            RecordSql(command.CommandText, isNonQuery: true);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            RecordSql(command.CommandText, isNonQuery: true);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result)
        {
            MaybeThrowFault();
            return result;
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrowFault();
            return ValueTask.FromResult(result);
        }

        private void RecordSql(string sql, bool isNonQuery)
        {
            if (Volatile.Read(ref _capturing) == 0)
            {
                return;
            }

            if (isNonQuery || SqlWritePattern().IsMatch(sql))
            {
                _writes.Enqueue(sql);
            }
            else
            {
                _reads.Enqueue(sql);
            }
        }

        private void MaybeThrowFault()
        {
            if (Interlocked.Exchange(ref _armFault, 0) == 1)
            {
                Interlocked.Increment(ref _faultHitCount);
                throw new InvalidOperationException("Simulated deterministic precommit fault for Slice I4 parity test.");
            }
        }
    }
}
