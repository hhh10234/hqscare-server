using System.Collections;
using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CareSchedule.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class CareScheduleIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly DateTimeOffset FixedBaseUtc = new(2026, 11, 23, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FixedAsOfDate = new(2026, 11, 23);
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private SettableTimeProvider _timeProvider = null!;
    private CareScheduleTestInterceptor _interceptor = null!;
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(FixedBaseUtc);
        _factory = new CustomWebApplicationFactory(timeProvider: _timeProvider);
    }

    [SetUp]
    public void SetUp()
    {
        _timeProvider.SetUtcNow(FixedBaseUtc);
        _timeProvider.ResetUtcNowReadCount();
        var requestFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<CareScheduleTestInterceptor>();
                services.AddSingleton<IInterceptor>(sp => sp.GetRequiredService<CareScheduleTestInterceptor>());
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        if (!parameters.ValidateLifetime)
                        {
                            return true;
                        }

                        if (!expires.HasValue)
                        {
                            return false;
                        }

                        var now = _timeProvider.GetUtcNow().UtcDateTime;
                        var skew = parameters.ClockSkew;

                        if (notBefore.HasValue && notBefore.Value > now + skew)
                        {
                            return false;
                        }

                        if (expires.Value < now - skew)
                        {
                            return false;
                        }

                        return true;
                    };
                });
            });
        });
        _client = requestFactory.CreateClient();
        _interceptor = requestFactory.Services.GetRequiredService<CareScheduleTestInterceptor>();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task IT_SKD_001_CanonicalOrchardRoute_ReturnsCompleteDtoSummaryDefaultsAndSnapshotTransaction()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);
        _interceptor.Reset();

        using var defaultResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule");
        Assert.That(defaultResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var defaultJson = await defaultResp.Content.ReadAsStringAsync();
        var defaultDto = JsonSerializer.Deserialize<CareScheduleResponse>(defaultJson, JsonOptions);

        using var explicitResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?pageNumber=1&pageSize=20");
        Assert.That(explicitResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var explicitJson = await explicitResp.Content.ReadAsStringAsync();
        var explicitDto = JsonSerializer.Deserialize<CareScheduleResponse>(explicitJson, JsonOptions);

        Assert.That(defaultDto, Is.Not.Null);
        Assert.That(explicitDto, Is.Not.Null);

        Guid[] expectedOrderIds =
        [
            ctx.TskB1Id, ctx.TskB2Id, ctx.TskA1_1Id, ctx.ExpA1_1Id, ctx.TskC1_1Id,
            ctx.TskA1_2Id, ctx.TskN1Id, ctx.ExpC1_1Id, ctx.TskN2Id
        ];

        Assert.Multiple(() =>
        {
            Assert.That(explicitJson, Is.EqualTo(defaultJson), "Omitted pagination must match pageNumber=1&pageSize=20.");
            Assert.That(defaultDto!.OrchardId, Is.EqualTo(ctx.OrchardId));
            Assert.That(defaultDto.CropSeasonId, Is.Null);
            Assert.That(defaultDto.CropSeasonName, Is.Null);
            Assert.That(defaultDto.HasSeasonalPlan, Is.Null);
            Assert.That(defaultDto.AsOfDate, Is.EqualTo(FixedAsOfDate));

            Assert.That(defaultDto.SummaryMetrics.TotalItems, Is.EqualTo(9));
            Assert.That(defaultDto.SummaryMetrics.OverdueCount, Is.EqualTo(3));
            Assert.That(defaultDto.SummaryMetrics.DueCount, Is.EqualTo(1));
            Assert.That(defaultDto.SummaryMetrics.WaitingVerificationCount, Is.EqualTo(1));
            Assert.That(defaultDto.SummaryMetrics.CompletedVerifiedCount, Is.EqualTo(2));
            Assert.That(defaultDto.SummaryMetrics.PlannedCount, Is.EqualTo(2));

            Assert.That(defaultDto.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedOrderIds));
            Assert.That(defaultDto.PagedTimeline.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(defaultDto.PagedTimeline.Metadata.PageSize, Is.EqualTo(20));
            Assert.That(defaultDto.PagedTimeline.Metadata.TotalCount, Is.EqualTo(9));
            Assert.That(defaultDto.PagedTimeline.Metadata.TotalPages, Is.EqualTo(1));
            Assert.That(defaultDto.PagedTimeline.Metadata.HasPreviousPage, Is.False);
            Assert.That(defaultDto.PagedTimeline.Metadata.HasNextPage, Is.False);

            Assert.That(_interceptor.ObservedIsolationLevels, Does.Contain(IsolationLevel.Snapshot),
                "CareSchedule read must run inside a single IsolationLevel.Snapshot transaction.");
        });
    }

    [Test]
    public async Task IT_SKD_002_ConvenienceCropSeasonRoute_MatchesCanonicalRouteWithSeasonFilter()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var convenienceResp = await _client.GetAsync($"/api/crop-seasons/{ctx.SeasonAId}/care-schedule?stageId={ctx.StageA1Id}");
        Assert.That(convenienceResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var convenienceJson = await convenienceResp.Content.ReadAsStringAsync();
        var convenienceDto = JsonSerializer.Deserialize<CareScheduleResponse>(convenienceJson, JsonOptions);

        using var canonicalResp = await _client.GetAsync(
            $"/api/orchards/{ctx.OrchardId}/care-schedule?cropSeasonId={ctx.SeasonAId}&stageId={ctx.StageA1Id}");
        Assert.That(canonicalResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var canonicalJson = await canonicalResp.Content.ReadAsStringAsync();

        Guid[] expectedIds = [ctx.TskA1_1Id, ctx.ExpA1_1Id, ctx.TskA1_2Id];

        Assert.Multiple(() =>
        {
            Assert.That(convenienceJson, Is.EqualTo(canonicalJson));
            Assert.That(convenienceDto, Is.Not.Null);
            Assert.That(convenienceDto!.HasSeasonalPlan, Is.True);
            Assert.That(convenienceDto.CropSeasonId, Is.EqualTo(ctx.SeasonAId));
            Assert.That(convenienceDto.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedIds));
            Assert.That(convenienceDto.SummaryMetrics.TotalItems, Is.EqualTo(3));
            Assert.That(convenienceDto.SummaryMetrics.OverdueCount, Is.EqualTo(3));
            Assert.That(convenienceDto.SummaryMetrics.PlannedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_SKD_003_OrchardOverviewAcrossSeasons_MergesActiveClosedNullSeasonAndExcludesInactiveStages()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var resp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        var returnedIds = dto!.PagedTimeline.Items.Select(i => i.Id).ToHashSet();

        Assert.Multiple(() =>
        {
            Assert.That(dto.HasSeasonalPlan, Is.Null);
            Assert.That(returnedIds.Contains(ctx.TskB1Id), Is.True, "Closed season Verified task must appear.");
            Assert.That(returnedIds.Contains(ctx.TskB2Id), Is.True, "Closed season Cancelled task must appear.");
            Assert.That(returnedIds.Contains(ctx.ExpA1_1Id), Is.True, "Active Stage A1 expected care must appear.");
            Assert.That(returnedIds.Contains(ctx.ExpC1_1Id), Is.True, "Active Stage C1 expected care must appear.");
            Assert.That(returnedIds.Contains(ctx.TskN1Id), Is.True, "Null-season task 1 must appear.");
            Assert.That(returnedIds.Contains(ctx.TskN2Id), Is.True, "Null-season task 2 must appear.");
            Assert.That(returnedIds.Contains(ctx.ExpA2_1Id), Is.False, "Inactive Stage A2 (NotStarted) must yield zero expected cares.");
            Assert.That(returnedIds.Contains(ctx.ExpB1Id), Is.False, "Closed Season B expected care must not appear.");
        });
    }

    [Test]
    public async Task IT_SKD_004_SeasonWithoutCarePlan_ReturnsHasSeasonalPlanFalseWithActualTasksOnly()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        Guid seasonWithoutPlanId;
        Guid tsk1Id;
        Guid tsk2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var zone = plant.PlantPosition!.PlantingRow!.Zone!;

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(1, "Stage 1").Value;
            sStage.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null);

            var season = CropSeason.Create(
                zone.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Season No Plan",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            var stage = season.AddStage(sStage.Id, 1, "Stage 1", new DateOnly(2026, 12, 30)).Value;
            typeof(CropSeasonStage).GetMethod("Activate", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(stage, [new DateOnly(2026, 11, 1)]);

            var tsk1 = CareTask.CreateRoutine(
                seeded.OrchardId,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                new DateOnly(2026, 11, 20),
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            var tsk2 = CareTask.CreateRoutine(
                seeded.OrchardId,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                new DateOnly(2026, 11, 25),
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;

            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);
            await db.CareTasks.AddRangeAsync(tsk1, tsk2);
            await db.SaveChangesAsync();

            seasonWithoutPlanId = season.Id;
            tsk1Id = tsk1.Id;
            tsk2Id = tsk2.Id;
        }

        using var resp = await _client.GetAsync($"/api/crop-seasons/{seasonWithoutPlanId}/care-schedule");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Guid[] expectedIds = [tsk1Id, tsk2Id];
        Assert.Multiple(() =>
        {
            Assert.That(dto!.HasSeasonalPlan, Is.False);
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(2));
            Assert.That(dto.SummaryMetrics.PlannedCount, Is.EqualTo(0));
            Assert.That(dto.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedIds));
            Assert.That(dto.PagedTimeline.Items.All(i => i.ItemKind == "ActualTask"), Is.True);
        });
    }

    [Test]
    public async Task IT_SKD_005_ClosedSeasonWithHistoricalPlan_ReturnsHasSeasonalPlanTrueAndPreservesActuals()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var resp = await _client.GetAsync($"/api/crop-seasons/{ctx.SeasonBId}/care-schedule");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Guid[] expectedIds = [ctx.TskB1Id, ctx.TskB2Id];
        Assert.Multiple(() =>
        {
            Assert.That(dto!.HasSeasonalPlan, Is.True);
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(2));
            Assert.That(dto.SummaryMetrics.PlannedCount, Is.EqualTo(0));
            Assert.That(dto.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedIds));
            Assert.That(dto.PagedTimeline.Items.Any(i => i.ItemKind == "ExpectedCare"), Is.False);
        });
    }

    [Test]
    public async Task IT_SKD_006_ReconciliationMatrixM1ThroughM9_EnforcesSqlQualificationAcrossAllPairs()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var expIds = new Dictionary<string, Guid>();
        var tskIds = new Dictionary<string, Guid>();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var zone = plant.PlantPosition!.PlantingRow!.Zone!;

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(1, "Matrix Stage").Value;

            string[] ruleKeys = ["M1", "M2", "M3", "M4", "M4b", "M5a", "M5b", "M6a", "M6b", "M7a", "M7b", "M8", "M9"];
            var actionByRule = new Dictionary<string, CareAction>();
            foreach (var key in ruleKeys)
            {
                actionByRule[key] = sStage.AddCareAction($"Action {key}", CareActionRecurrence.Recurring, 7, null).Value;
            }

            var season = CropSeason.Create(
                zone.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Matrix Season",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            season.ApplyCarePlan(lifecycle, new DateOnly(2026, 11, 1));
            var stage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);

            ExpectedCare GetExp(string key, DateOnly date)
            {
                var ec = stage.ExpectedCares.Single(e => e.CareActionId == actionByRule[key].Id);
                SetExpectedDate(ec, date);
                expIds[key] = ec.Id;
                return ec;
            }

            CareTask AddTask(string label, ExpectedCare ec, DateOnly date, CareTaskStatus status)
            {
                var currentDate = ec.ExpectedDate;
                if (!ec.IsWithinDueWindow(date))
                {
                    SetExpectedDate(ec, date);
                }
                var taskResult = CareTask.CreateRoutine(
                    seeded.OrchardId,
                    season.Id,
                    stage.Id,
                    CareTaskTargetScope.Zone,
                    date,
                    cropSeason: season,
                    cropSeasonStage: stage,
                    expectedCareId: ec.Id,
                    expectedCare: ec,
                    targetZoneId: zone.Id,
                    targetZone: zone);
                Assert.That(taskResult.IsSuccess, Is.True, taskResult.Error.Code);
                var t = taskResult.Value;
                SetExpectedDate(ec, currentDate);
                db.CareTasks.Add(t);
                if (status != CareTaskStatus.Scheduled)
                {
                    db.Entry(t).Property(x => x.Status).CurrentValue = status;
                }

                tskIds[label] = t.Id;
                return t;
            }

            var exp01 = GetExp("M1", new DateOnly(2026, 11, 20));
            AddTask("TSK-01", exp01, new DateOnly(2026, 11, 20), CareTaskStatus.Scheduled);

            var exp02 = GetExp("M2", new DateOnly(2026, 11, 20));
            AddTask("TSK-02", exp02, new DateOnly(2026, 11, 20), CareTaskStatus.InProgress);

            var exp03 = GetExp("M3", new DateOnly(2026, 11, 20));
            AddTask("TSK-03", exp03, new DateOnly(2026, 11, 20), CareTaskStatus.Completed);

            var exp04 = GetExp("M4", new DateOnly(2026, 11, 20));
            AddTask("TSK-04A", exp04, new DateOnly(2026, 11, 18), CareTaskStatus.Cancelled);
            AddTask("TSK-04B", exp04, new DateOnly(2026, 11, 21), CareTaskStatus.Scheduled);

            var exp04b = GetExp("M4b", new DateOnly(2026, 11, 20));
            AddTask("TSK-04C", exp04b, new DateOnly(2026, 11, 18), CareTaskStatus.Cancelled);
            AddTask("TSK-04D", exp04b, new DateOnly(2026, 11, 21), CareTaskStatus.Completed);

            var exp05a = GetExp("M5a", new DateOnly(2026, 11, 25));
            AddTask("TSK-V1a", exp05a, new DateOnly(2026, 11, 10), CareTaskStatus.Verified);
            AddTask("TSK-V1b", exp05a, new DateOnly(2026, 11, 20), CareTaskStatus.Verified);

            var exp05b = GetExp("M5b", new DateOnly(2026, 11, 25));
            AddTask("TSK-V2a", exp05b, new DateOnly(2026, 11, 10), CareTaskStatus.Verified);
            AddTask("TSK-V2b", exp05b, new DateOnly(2026, 11, 20), CareTaskStatus.Verified);
            AddTask("TSK-C1", exp05b, new DateOnly(2026, 11, 15), CareTaskStatus.Cancelled);

            var exp06a = GetExp("M6a", new DateOnly(2026, 11, 20));
            AddTask("TSK-V3a", exp06a, new DateOnly(2026, 11, 12), CareTaskStatus.Verified);
            AddTask("TSK-V3b", exp06a, new DateOnly(2026, 11, 20), CareTaskStatus.Verified);

            var exp06b = GetExp("M6b", new DateOnly(2026, 11, 20));
            AddTask("TSK-V4a", exp06b, new DateOnly(2026, 11, 12), CareTaskStatus.Verified);
            AddTask("TSK-V4b", exp06b, new DateOnly(2026, 11, 20), CareTaskStatus.Verified);
            AddTask("TSK-C2", exp06b, new DateOnly(2026, 11, 15), CareTaskStatus.Cancelled);

            var exp07a = GetExp("M7a", new DateOnly(2026, 11, 15));
            AddTask("TSK-V5a", exp07a, new DateOnly(2026, 11, 10), CareTaskStatus.Verified);
            AddTask("TSK-V5b", exp07a, new DateOnly(2026, 11, 20), CareTaskStatus.Verified);

            var exp07b = GetExp("M7b", new DateOnly(2026, 11, 15));
            AddTask("TSK-V6a", exp07b, new DateOnly(2026, 11, 10), CareTaskStatus.Verified);
            AddTask("TSK-V6b", exp07b, new DateOnly(2026, 11, 20), CareTaskStatus.Verified);
            AddTask("TSK-C3", exp07b, new DateOnly(2026, 11, 18), CareTaskStatus.Cancelled);

            _ = GetExp("M8", new DateOnly(2026, 11, 26));

            var exp09 = GetExp("M9", new DateOnly(2026, 11, 27));
            AddTask("TSK-C4", exp09, new DateOnly(2026, 11, 19), CareTaskStatus.Cancelled);
            AddTask("TSK-C5", exp09, new DateOnly(2026, 11, 22), CareTaskStatus.Cancelled);

            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);
            await db.SaveChangesAsync();
        }

        using var resp = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule?pageNumber=1&pageSize=50");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        var returnedIds = dto!.PagedTimeline.Items.Select(i => i.Id).ToHashSet();
        string[] hiddenExpectedKeys = ["M1", "M2", "M3", "M4", "M4b", "M6a", "M6b", "M7a", "M7b"];
        string[] visibleExpectedKeys = ["M5a", "M5b", "M8", "M9"];

        Assert.Multiple(() =>
        {
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(tskIds.Count + visibleExpectedKeys.Length));
            Assert.That(dto.PagedTimeline.Items, Has.Count.EqualTo(tskIds.Count + visibleExpectedKeys.Length));

            foreach (var key in hiddenExpectedKeys)
            {
                Assert.That(returnedIds.Contains(expIds[key]), Is.False, $"Rule {key} expected care must be hidden.");
            }

            foreach (var key in visibleExpectedKeys)
            {
                Assert.That(returnedIds.Contains(expIds[key]), Is.True, $"Rule {key} expected care must be visible.");
            }

            foreach (var (label, taskId) in tskIds)
            {
                Assert.That(returnedIds.Contains(taskId), Is.True, $"Actual task {label} must always be preserved.");
            }
        });
    }

    [Test]
    public async Task IT_SKD_007_LinkedIdSubsumptionDisplayRule_HidesPostponedExpectedWhenOpenTaskExists()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        Guid exp10Id;
        Guid openTaskId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var zone = plant.PlantPosition!.PlantingRow!.Zone!;

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(1, "Subsumption Stage").Value;
            var action = sStage.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null).Value;

            var season = CropSeason.Create(
                zone.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Subsumption Season",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            season.ApplyCarePlan(lifecycle, new DateOnly(2026, 11, 1));
            var stage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
            var exp10 = stage.ExpectedCares.Single(e => e.CareActionId == action.Id);
            var taskDate = new DateOnly(2026, 11, 10);
            SetExpectedDate(exp10, taskDate);

            var taskResult = CareTask.CreateRoutine(
                seeded.OrchardId,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                taskDate,
                cropSeason: season,
                cropSeasonStage: stage,
                expectedCareId: exp10.Id,
                expectedCare: exp10,
                targetZoneId: zone.Id,
                targetZone: zone);
            Assert.That(taskResult.IsSuccess, Is.True, taskResult.Error.Code);
            var openTask = taskResult.Value;
            SetExpectedDate(exp10, new DateOnly(2026, 11, 28));

            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);
            db.CareTasks.Add(openTask);
            await db.SaveChangesAsync();

            exp10Id = exp10.Id;
            openTaskId = openTask.Id;
        }

        using var resp = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.PagedTimeline.Items.Any(i => i.Id == exp10Id), Is.False,
                "Postponed ExpectedCare EXP-10 must be hidden when linked open task exists.");
            var tsk = dto.PagedTimeline.Items.SingleOrDefault(i => i.Id == openTaskId);
            Assert.That(tsk, Is.Not.Null);
            Assert.That(tsk!.Status, Is.EqualTo("Scheduled"));
            Assert.That(tsk.ScheduledDate, Is.EqualTo(new DateOnly(2026, 11, 10)));
        });
    }

    [Test]
    public async Task IT_SKD_008_GlobalDeterministicOrdering_OrdersByScheduledDateItemKindAndIdAscending()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var sharedDate = new DateOnly(2026, 11, 25);

        Guid[] sortedGuids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        Array.Sort(sortedGuids, (a, b) => new SqlGuid(a).CompareTo(new SqlGuid(b)));
        var smallestGuidForExpected = sortedGuids[0];
        var smallerTaskGuid = sortedGuids[1];
        var largerTaskGuid = sortedGuids[2];

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var zone = plant.PlantPosition!.PlantingRow!.Zone!;

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(1, "Tie-Break Stage").Value;
            var action = sStage.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null).Value;

            var season = CropSeason.Create(
                zone.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Ordering Season",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            season.ApplyCarePlan(lifecycle, new DateOnly(2026, 11, 1));
            var stage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
            var exp = stage.ExpectedCares.Single(e => e.CareActionId == action.Id);
            SetExpectedDate(exp, sharedDate);
            SetEntityId(exp, smallestGuidForExpected);

            var taskLarger = CareTask.CreateRoutine(
                seeded.OrchardId,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                sharedDate,
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            SetEntityId(taskLarger, largerTaskGuid);

            var taskSmaller = CareTask.CreateRoutine(
                seeded.OrchardId,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                sharedDate,
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            SetEntityId(taskSmaller, smallerTaskGuid);

            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);
            await db.CareTasks.AddRangeAsync(taskLarger, taskSmaller);
            await db.SaveChangesAsync();
        }

        using var resp = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Guid[] expectedOrder = [smallerTaskGuid, largerTaskGuid, smallestGuidForExpected];
        Assert.That(dto!.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedOrder),
            "Items sharing scheduledDate must order ActualTask (1) before ExpectedCare (2) regardless of lower ExpectedCare GUID, then by Id ASC.");
    }

    [Test]
    public async Task IT_SKD_009_MultiFilterConjunctionAndPositiveCareTypeFilter_FiltersBothBranchesBeforeSummaryAndPaging()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        var multiFilterUrl = $"/api/orchards/{ctx.OrchardId}/care-schedule" +
                             $"?zoneId={ctx.ZoneZ1Id}" +
                             $"&fromDate=2026-11-20" +
                             $"&toDate=2026-11-26" +
                             $"&status=Scheduled,InProgress,Planned" +
                             $"&operationalState=Overdue,Due";

        using var multiResp = await _client.GetAsync(multiFilterUrl);
        Assert.That(multiResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var multiDto = await multiResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(multiDto, Is.Not.Null);

        Guid[] expectedMultiIds = [ctx.ExpA1_1Id, ctx.TskA1_2Id];

        using var careTypeResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?careType=Recurring");
        Assert.That(careTypeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var careTypeDto = await careTypeResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(careTypeDto, Is.Not.Null);

        Guid[] expectedCareTypeIds = [ctx.TskB1Id, ctx.TskB2Id, ctx.TskA1_1Id, ctx.ExpA1_1Id, ctx.TskA1_2Id];

        Assert.Multiple(() =>
        {
            Assert.That(multiDto!.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedMultiIds));
            Assert.That(multiDto.SummaryMetrics.TotalItems, Is.EqualTo(2));
            Assert.That(multiDto.SummaryMetrics.OverdueCount, Is.EqualTo(2));
            Assert.That(multiDto.SummaryMetrics.DueCount, Is.EqualTo(0));
            Assert.That(multiDto.SummaryMetrics.WaitingVerificationCount, Is.EqualTo(0));
            Assert.That(multiDto.SummaryMetrics.CompletedVerifiedCount, Is.EqualTo(0));
            Assert.That(multiDto.SummaryMetrics.PlannedCount, Is.EqualTo(1));

            Assert.That(careTypeDto!.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedCareTypeIds));
            Assert.That(careTypeDto.SummaryMetrics.TotalItems, Is.EqualTo(5));
            Assert.That(careTypeDto.SummaryMetrics.OverdueCount, Is.EqualTo(3));
            Assert.That(careTypeDto.SummaryMetrics.DueCount, Is.EqualTo(0));
            Assert.That(careTypeDto.SummaryMetrics.WaitingVerificationCount, Is.EqualTo(0));
            Assert.That(careTypeDto.SummaryMetrics.CompletedVerifiedCount, Is.EqualTo(1));
            Assert.That(careTypeDto.SummaryMetrics.PlannedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_SKD_010_SpatialZoneGraphFiltering_IncludesAllFourActualScopesAndZoneExpectedCares()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        Guid zoneZ1Id;
        Guid zoneZ2Id;
        Guid tskZoneId;
        Guid tskRowId;
        Guid tskPlantId;
        Guid tskSpecificId;
        Guid expZ1Id;
        Guid expZ2Id;
        Guid tskZ2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plantZ1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var rowZ1 = plantZ1.PlantPosition!.PlantingRow!;
            var zoneZ1 = rowZ1.Zone!;
            zoneZ1Id = zoneZ1.Id;

            var zoneZ2LegacyCode = "Z2";
            var zoneZ2 = Zone.Create(seeded.OrchardId, "South Zone", Square(106.5, 10.5, 106.7, 10.7));
            zoneZ2Id = zoneZ2.Id;
            var rowZ2LegacyCode = "ROW-Z2";
            var rowZ2 = PlantingRow.Create(zoneZ2.Id, "Row Z2",
                GeometryFactory.CreateLineString([new Coordinate(106.52, 10.52), new Coordinate(106.68, 10.68)]));
            var posZ2 = PlantPosition.Create(rowZ2.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.55, 10.55)));
            var plantZ2 = Plant.Create(posZ2.Id, seeded.VarietyId, FixedAsOfDate.AddDays(-30), FixedAsOfDate).Value;
            SetPlantNav(plantZ2, posZ2, rowZ2, zoneZ2);

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStageZ1 = lStage.AddSeasonalStage(1, "Stage Z1").Value;
            sStageZ1.AddCareAction("Action Z1", CareActionRecurrence.Recurring, 7, null);
            var sStageZ2 = lStage.AddSeasonalStage(2, "Stage Z2").Value;
            sStageZ2.AddCareAction("Action Z2", CareActionRecurrence.Recurring, 7, null);

            var seasonZ1 = CropSeason.Create(
                zoneZ1.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStageZ1.Id,
                "Season Z1",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zoneZ1).Value;
            seasonZ1.ApplyCarePlan(lifecycle, new DateOnly(2026, 11, 1));
            var activeZ1 = seasonZ1.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
            var expZ1 = activeZ1.ExpectedCares.Single();
            SetExpectedDate(expZ1, new DateOnly(2026, 11, 25));
            expZ1Id = expZ1.Id;

            var seasonZ2 = CropSeason.Create(
                zoneZ2.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStageZ2.Id,
                "Season Z2",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zoneZ2).Value;
            seasonZ2.ApplyCarePlan(lifecycle, new DateOnly(2026, 11, 1));
            var activeZ2 = seasonZ2.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
            var expZ2 = activeZ2.ExpectedCares.Single();
            SetExpectedDate(expZ2, new DateOnly(2026, 11, 26));
            expZ2Id = expZ2.Id;

            var tskZone = CareTask.CreateRoutine(seeded.OrchardId, seasonZ1.Id, activeZ1.Id, CareTaskTargetScope.Zone,
                new DateOnly(2026, 11, 20), cropSeason: seasonZ1, cropSeasonStage: activeZ1, targetZoneId: zoneZ1.Id, targetZone: zoneZ1).Value;
            var tskRow = CareTask.CreateRoutine(seeded.OrchardId, seasonZ1.Id, activeZ1.Id, CareTaskTargetScope.Row,
                new DateOnly(2026, 11, 21), cropSeason: seasonZ1, cropSeasonStage: activeZ1, targetRowId: rowZ1.Id, targetRow: rowZ1, targetRowZone: zoneZ1).Value;
            var tskPlant = CareTask.CreateRoutine(seeded.OrchardId, seasonZ1.Id, activeZ1.Id, CareTaskTargetScope.Plant,
                new DateOnly(2026, 11, 22), cropSeason: seasonZ1, cropSeasonStage: activeZ1, targetPlantId: plantZ1.Id, targetPlant: plantZ1).Value;
            var tskSpecific = CareTask.CreateRoutine(seeded.OrchardId, seasonZ1.Id, activeZ1.Id, CareTaskTargetScope.SpecificPlants,
                new DateOnly(2026, 11, 23), cropSeason: seasonZ1, cropSeasonStage: activeZ1, targetZoneId: zoneZ1.Id, targetZone: zoneZ1, specificPlants: [plantZ1]).Value;
            var tskZ2 = CareTask.CreateRoutine(seeded.OrchardId, seasonZ2.Id, activeZ2.Id, CareTaskTargetScope.Plant,
                new DateOnly(2026, 11, 24), cropSeason: seasonZ2, cropSeasonStage: activeZ2, targetPlantId: plantZ2.Id, targetPlant: plantZ2).Value;

            db.Zones.Add(zoneZ2);
            db.Entry(zoneZ2).SetLegacyCatalogCode("ZoneCode", zoneZ2LegacyCode);
            db.PlantingRows.Add(rowZ2);
            db.Entry(rowZ2).SetLegacyCatalogCode("RowCode", rowZ2LegacyCode);
            db.PlantPositions.Add(posZ2);
            db.Plants.Add(plantZ2);
            db.VarietyLifecycles.Add(lifecycle);
            await db.CropSeasons.AddRangeAsync(seasonZ1, seasonZ2);
            await db.CareTasks.AddRangeAsync(tskZone, tskRow, tskPlant, tskSpecific, tskZ2);
            await db.SaveChangesAsync();

            tskZoneId = tskZone.Id;
            tskRowId = tskRow.Id;
            tskPlantId = tskPlant.Id;
            tskSpecificId = tskSpecific.Id;
            tskZ2Id = tskZ2.Id;
        }

        using var resp = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule?zoneId={zoneZ1Id}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        var ids = dto!.PagedTimeline.Items.Select(i => i.Id).ToHashSet();
        Assert.Multiple(() =>
        {
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(5));
            Assert.That(ids.Contains(tskZoneId), Is.True);
            Assert.That(ids.Contains(tskRowId), Is.True);
            Assert.That(ids.Contains(tskPlantId), Is.True);
            Assert.That(ids.Contains(tskSpecificId), Is.True);
            Assert.That(ids.Contains(expZ1Id), Is.True);
            Assert.That(ids.Contains(expZ2Id), Is.False, $"ExpectedCare in Zone Z2 ({zoneZ2Id}) must be excluded.");
            Assert.That(ids.Contains(tskZ2Id), Is.False, $"CareTask in Zone Z2 ({zoneZ2Id}) must be excluded.");
        });
    }

    [Test]
    public async Task IT_SKD_011_MultiPlantTaskInSameZone_DeduplicatedInItemsAndSummaryMetrics()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        Guid zoneZ1Id;
        Guid specificTaskId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var row = plant1.PlantPosition!.PlantingRow!;
            var zone = row.Zone!;
            zoneZ1Id = zone.Id;

            var pos2 = PlantPosition.Create(row.Id, 2, GeometryFactory.CreatePoint(new Coordinate(106.16, 10.16)));
            var pos3 = PlantPosition.Create(row.Id, 3, GeometryFactory.CreatePoint(new Coordinate(106.17, 10.17)));
            var plant2 = Plant.Create(pos2.Id, seeded.VarietyId, FixedAsOfDate.AddDays(-30), FixedAsOfDate).Value;
            var plant3 = Plant.Create(pos3.Id, seeded.VarietyId, FixedAsOfDate.AddDays(-30), FixedAsOfDate).Value;
            SetPlantNav(plant2, pos2, row, zone);
            SetPlantNav(plant3, pos3, row, zone);

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(1, "Stage 1").Value;
            var season = CropSeason.Create(
                zone.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Multi-Plant Season",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            var stage = season.AddStage(sStage.Id, 1, "Stage 1", new DateOnly(2026, 12, 30)).Value;

            var multiTask = CareTask.CreateRoutine(
                seeded.OrchardId,
                season.Id,
                stage.Id,
                CareTaskTargetScope.SpecificPlants,
                new DateOnly(2026, 11, 24),
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone,
                specificPlants: [plant1, plant2, plant3]).Value;

            await db.PlantPositions.AddRangeAsync(pos2, pos3);
            await db.Plants.AddRangeAsync(plant2, plant3);
            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);
            db.CareTasks.Add(multiTask);
            await db.SaveChangesAsync();

            specificTaskId = multiTask.Id;
        }

        using var resp = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule?zoneId={zoneZ1Id}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.PagedTimeline.Items.Count(i => i.Id == specificTaskId), Is.EqualTo(1),
                "Task targeting 3 plants in same zone must appear exactly once.");
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_SKD_012_StatusFilter_IsolatesExpectedPlannedVsActualTaskStatuses()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var plannedResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?status=Planned");
        Assert.That(plannedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var plannedDto = await plannedResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        using var openTasksResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?status=Scheduled,InProgress");
        Assert.That(openTasksResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var openTasksDto = await openTasksResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(plannedDto, Is.Not.Null);
            Assert.That(plannedDto!.PagedTimeline.Items, Has.Count.EqualTo(2));
            Assert.That(plannedDto.PagedTimeline.Items.All(i => i.ItemKind == "ExpectedCare" && i.Status == "Planned"), Is.True);

            Assert.That(openTasksDto, Is.Not.Null);
            Assert.That(openTasksDto!.PagedTimeline.Items, Has.Count.EqualTo(4));
            Assert.That(openTasksDto.PagedTimeline.Items.All(i =>
                i.ItemKind == "ActualTask" && (i.Status == "Scheduled" || i.Status == "InProgress")), Is.True);
        });
    }

    [Test]
    public async Task IT_SKD_013_OperationalStateFilter_ReturnsMatchingItemsAcrossBothBranchesWithPrecedence()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var resp = await _client.GetAsync(
            $"/api/orchards/{ctx.OrchardId}/care-schedule?operationalState=WaitingVerification,Overdue");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Guid[] expectedIds = [ctx.TskA1_1Id, ctx.ExpA1_1Id, ctx.TskC1_1Id, ctx.TskA1_2Id];
        Assert.Multiple(() =>
        {
            Assert.That(dto!.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedIds));
            Assert.That(dto.PagedTimeline.Items.Single(i => i.Id == ctx.TskC1_1Id).OperationalState, Is.EqualTo("WaitingVerification"));
            Assert.That(dto.PagedTimeline.Items.Single(i => i.Id == ctx.ExpA1_1Id).OperationalState, Is.EqualTo("Overdue"));
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task IT_SKD_014_SummaryMetricsComputedPrePagination_DoesNotOverlapOverdueAndDue()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var resp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?pageSize=2&pageNumber=1");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.PagedTimeline.Items, Has.Count.EqualTo(2));
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(9));
            Assert.That(dto.SummaryMetrics.OverdueCount, Is.EqualTo(3));
            Assert.That(dto.SummaryMetrics.DueCount, Is.EqualTo(1));
            Assert.That(dto.SummaryMetrics.WaitingVerificationCount, Is.EqualTo(1));
            Assert.That(dto.SummaryMetrics.CompletedVerifiedCount, Is.EqualTo(2));
            Assert.That(dto.SummaryMetrics.PlannedCount, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task IT_SKD_015_DirectDtoProjectionAndBoundedMaterialization_UsesOffsetFetchAvoidsSelectStarAndBoundsRows()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var zone = plant.PlantPosition!.PlantingRow!.Zone!;

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(1, "Large Stage").Value;
            for (var i = 0; i < 200; i++)
            {
                sStage.AddCareAction($"Action {i:D3}", CareActionRecurrence.Recurring, 7, null);
            }

            var season = CropSeason.Create(
                zone.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Large Season",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            season.ApplyCarePlan(lifecycle, new DateOnly(2026, 11, 1));
            var stage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);

            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);

            for (var i = 0; i < 500; i++)
            {
                var task = CareTask.CreateRoutine(
                    seeded.OrchardId,
                    season.Id,
                    stage.Id,
                    CareTaskTargetScope.Zone,
                    new DateOnly(2026, 11, 1).AddDays(i % 60),
                    cropSeason: season,
                    cropSeasonStage: stage,
                    targetZoneId: zone.Id,
                    targetZone: zone).Value;
                db.CareTasks.Add(task);
            }

            await db.SaveChangesAsync();
        }

        _interceptor.Reset();
        _interceptor.MeasurePagedReaderRows = true;

        using var resp = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule?pageNumber=2&pageSize=20");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        var pagedSql = _interceptor.ReadCommands.FirstOrDefault(cmd =>
            cmd.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
            cmd.Contains("FETCH NEXT", StringComparison.OrdinalIgnoreCase));

        Assert.Multiple(() =>
        {
            Assert.That(dto!.SummaryMetrics.TotalItems, Is.EqualTo(700));
            Assert.That(dto.PagedTimeline.Items, Has.Count.EqualTo(20));
            Assert.That(pagedSql, Is.Not.Null, "Paged timeline SQL must contain OFFSET ... FETCH NEXT.");
            Assert.That(pagedSql, Does.Not.Contain("SELECT *"), "SQL projection must avoid SELECT *.");
            Assert.That(_interceptor.PagedQueryRowsRead, Is.EqualTo(20),
                "Database result rows returned for paged query must be strictly bounded by pageSize=20.");
        });
    }

    [Test]
    public async Task IT_SKD_016_ReaderScopedReadOnlyAndNoTracking_IssuesZeroWritesZeroSaveChangesEmptyTrackerZeroAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        int auditCountBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            auditCountBefore = await db.ChangeHistories.CountAsync();
        }

        _interceptor.Reset();

        using var canonicalResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule");
        Assert.That(canonicalResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawJson = await canonicalResp.Content.ReadAsStringAsync();

        using var convenienceResp = await _client.GetAsync($"/api/crop-seasons/{ctx.SeasonAId}/care-schedule");
        Assert.That(convenienceResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        int auditCountAfter;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            auditCountAfter = await db.ChangeHistories.CountAsync();
        }

        string[] forbiddenKeys =
        [
            "invitationToken", "InvitationToken",
            "protectedToken", "ProtectedToken",
            "tokenHash", "TokenHash",
            "clientIp", "ClientIp",
            "auditIp", "AuditIp"
        ];

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.WriteCommands, Is.Empty, "GET care-schedule must execute zero INSERT/UPDATE/DELETE statements.");
            Assert.That(_interceptor.SaveChangesCalls, Is.EqualTo(0), "GET care-schedule must never invoke SaveChanges.");
            Assert.That(_interceptor.MaxObservedTrackedEntities, Is.EqualTo(0),
                "Reader DbContext ChangeTracker must track zero entities (AsNoTracking).");
            Assert.That(auditCountAfter, Is.EqualTo(auditCountBefore), "GET care-schedule must write zero ChangeHistory records.");
            foreach (var key in forbiddenKeys)
            {
                Assert.That(rawJson, Does.Not.Contain($"\"{key}\""), $"Response must not expose confidential key '{key}'.");
            }
        });
    }

    [Test]
    public async Task IT_SKD_017_PaginationOffsetOverflow_BlocksBeforeDatabaseAndReturns400OutOfRange()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);
        _interceptor.Reset();

        using var resp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?pageNumber=150000000&pageSize=20");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(resp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await resp.Content.ReadAsStringAsync();
        AssertValidationProblemDetails(body, expectedField: "pageNumber", expectedCode: "Common.PageNumber.OutOfRange");
        Assert.That(_interceptor.ScheduleReadCommands, Is.Empty, "Validation must block offset overflow before any SQL query.");
    }

    [Test]
    public async Task IT_SKD_018_PageBeyondTotalCount_Returns200EmptyItemsWithoutClampingMetadata()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var resp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?pageNumber=999&pageSize=20");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await resp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.PagedTimeline.Items, Is.Empty);
            Assert.That(dto.PagedTimeline.Metadata.PageNumber, Is.EqualTo(999));
            Assert.That(dto.PagedTimeline.Metadata.PageSize, Is.EqualTo(20));
            Assert.That(dto.PagedTimeline.Metadata.TotalCount, Is.EqualTo(9));
            Assert.That(dto.PagedTimeline.Metadata.TotalPages, Is.EqualTo(1));
            Assert.That(dto.PagedTimeline.Metadata.HasPreviousPage, Is.True);
            Assert.That(dto.PagedTimeline.Metadata.HasNextPage, Is.False);
            Assert.That(dto.SummaryMetrics.TotalItems, Is.EqualTo(9));
        });
    }

    [Test]
    public async Task IT_SKD_019_DateRangeValidation_BlocksInvalidRangePreDbAndAllowsSingleDateBoundary()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);
        _interceptor.Reset();

        using var invalidResp = await _client.GetAsync(
            $"/api/orchards/{ctx.OrchardId}/care-schedule?fromDate=2026-11-20&toDate=2026-11-10");
        Assert.That(invalidResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(invalidResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var invalidBody = await invalidResp.Content.ReadAsStringAsync();
        AssertValidationProblemDetails(invalidBody, expectedField: "dateRange", expectedCode: "CareSchedule.DateRange.Invalid");
        Assert.That(_interceptor.ScheduleReadCommands, Is.Empty, "fromDate > toDate must be rejected before SQL execution.");

        using var validResp = await _client.GetAsync(
            $"/api/orchards/{ctx.OrchardId}/care-schedule?fromDate=2026-11-10&toDate=2026-11-10");
        Assert.That(validResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var validDto = await validResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(validDto, Is.Not.Null);
        Guid[] expectedBoundaryIds = [ctx.TskA1_1Id];
        Assert.That(validDto!.PagedTimeline.Items.Select(i => i.Id), Is.EqualTo(expectedBoundaryIds));
    }

    [Test]
    public async Task IT_SKD_020_PaginationBoundaries_RejectsInvalidPreDbAndAcceptsMinMaxPageSize()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);
        _interceptor.Reset();

        (string Query, string Field, string Code)[] invalidCases =
        [
            ("pageNumber=0", "pageNumber", "Common.PageNumber.OutOfRange"),
            ("pageNumber=-1", "pageNumber", "Common.PageNumber.OutOfRange"),
            ("pageSize=0", "pageSize", "Common.PageSize.OutOfRange"),
            ("pageSize=101", "pageSize", "Common.PageSize.OutOfRange")
        ];

        foreach (var (query, field, code) in invalidCases)
        {
            using var resp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?{query}");
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"Query '{query}' must return 400.");
            var body = await resp.Content.ReadAsStringAsync();
            AssertValidationProblemDetails(body, field, code);
        }

        Assert.That(_interceptor.ScheduleReadCommands, Is.Empty, "Invalid pagination bounds must block before database query.");

        using var minResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?pageNumber=1&pageSize=1");
        Assert.That(minResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var minDto = await minResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        using var maxResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?pageNumber=1&pageSize=100");
        Assert.That(maxResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var maxDto = await maxResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(minDto!.PagedTimeline.Items, Has.Count.EqualTo(1));
            Assert.That(minDto.PagedTimeline.Metadata.PageSize, Is.EqualTo(1));
            Assert.That(maxDto!.PagedTimeline.Items, Has.Count.EqualTo(9));
            Assert.That(maxDto.PagedTimeline.Metadata.PageSize, Is.EqualTo(100));
        });
    }

    [Test]
    public async Task IT_SKD_021_CommaListFilterBoundaries_TrimsValidListsAndRejectsEmptyOrUnknownTokens()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);

        using var validStatusResp = await _client.GetAsync(
            $"/api/orchards/{ctx.OrchardId}/care-schedule?status={Uri.EscapeDataString(" Scheduled , InProgress , planned ")}");
        Assert.That(validStatusResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var validStatusDto = await validStatusResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        using var validOpResp = await _client.GetAsync(
            $"/api/orchards/{ctx.OrchardId}/care-schedule?operationalState={Uri.EscapeDataString(" waitingverification , overdue ")}");
        Assert.That(validOpResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var validOpDto = await validOpResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(validStatusDto!.PagedTimeline.Items, Has.Count.EqualTo(6));
            Assert.That(validOpDto!.PagedTimeline.Items, Has.Count.EqualTo(4));
        });

        (string Query, string Field, string Code)[] invalidCases =
        [
            ($"status={Uri.EscapeDataString(" ,,, ")}", "status", "CareSchedule.Status.Invalid"),
            ($"operationalState={Uri.EscapeDataString(",,")}", "operationalState", "CareSchedule.OperationalState.Invalid"),
            ($"status={Uri.EscapeDataString("Scheduled, 2, Done")}", "status", "CareSchedule.Status.Invalid"),
            ("operationalState=Pending", "operationalState", "CareSchedule.OperationalState.Invalid")
        ];

        foreach (var (query, field, code) in invalidCases)
        {
            using var resp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule?{query}");
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"Query '{query}' must return 400.");
            var body = await resp.Content.ReadAsStringAsync();
            AssertValidationProblemDetails(body, field, code);
        }
    }

    [Test]
    public async Task IT_SKD_022_VietnamUtcPlus7RolloverAndSingleRequestSnapshotInvariance()
    {
        // Set clock near Vietnam midnight before user login so JWT stays valid across 16:59:59Z -> 17:00:00Z.
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 23, 16, 55, 0, TimeSpan.Zero));
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        Guid scheduledId;
        Guid completedId;
        Guid verifiedId;
        Guid cancelledId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);
            var zone = plant.PlantPosition!.PlantingRow!.Zone!;

            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 11, 1), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(1, "Midnight Stage").Value;
            var season = CropSeason.Create(
                zone.Id,
                seeded.VarietyId,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Midnight Season",
                new DateOnly(2026, 11, 1),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            var stage = season.AddStage(sStage.Id, 1, "Stage 1", new DateOnly(2026, 12, 30)).Value;

            var midDate = new DateOnly(2026, 11, 23);
            var tScheduled = CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, midDate,
                cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone).Value;
            var tCompleted = CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, midDate,
                cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone).Value;
            var tVerified = CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, midDate,
                cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone).Value;
            var tCancelled = CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, midDate,
                cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone).Value;

            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);
            await db.CareTasks.AddRangeAsync(tScheduled, tCompleted, tVerified, tCancelled);
            db.Entry(tCompleted).Property(t => t.Status).CurrentValue = CareTaskStatus.Completed;
            db.Entry(tVerified).Property(t => t.Status).CurrentValue = CareTaskStatus.Verified;
            db.Entry(tCancelled).Property(t => t.Status).CurrentValue = CareTaskStatus.Cancelled;
            await db.SaveChangesAsync();

            scheduledId = tScheduled.Id;
            completedId = tCompleted.Id;
            verifiedId = tVerified.Id;
            cancelledId = tCancelled.Id;
        }

        // Request 1: 16:59:59Z == 2026-11-23 23:59:59 UTC+7 -> Due
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 23, 16, 59, 59, TimeSpan.Zero));
        using var resp1 = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule");
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto1 = await resp1.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        // Request 2: 17:00:00Z == 2026-11-24 00:00:00 UTC+7 -> Overdue
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 23, 17, 0, 0, TimeSpan.Zero));
        using var resp2 = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule");
        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto2 = await resp2.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        // Single request: start at 16:59:59Z, advance clock past midnight after first SQL read inside CareSchedule query
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 23, 16, 59, 59, TimeSpan.Zero));
        _interceptor.Reset();
        var readsAtFirstSql = 0;
        _interceptor.OnFirstSnapshotReaderExecuted = () =>
        {
            readsAtFirstSql = _timeProvider.UtcNowReadCount;
            _timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 23, 17, 0, 1, TimeSpan.Zero));
        };

        using var respSingle = await _client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-schedule");
        var utcReadsDuringSqlWindow = _timeProvider.UtcNowReadCount - readsAtFirstSql;
        Assert.That(respSingle.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dtoSingle = await respSingle.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            var r1Sched = dto1!.PagedTimeline.Items.Single(i => i.Id == scheduledId);
            Assert.That(dto1.AsOfDate, Is.EqualTo(new DateOnly(2026, 11, 23)));
            Assert.That(r1Sched.IsDue, Is.True);
            Assert.That(r1Sched.IsOverdue, Is.False);
            Assert.That(r1Sched.OperationalState, Is.EqualTo("Due"));

            var r2Sched = dto2!.PagedTimeline.Items.Single(i => i.Id == scheduledId);
            var r2Comp = dto2.PagedTimeline.Items.Single(i => i.Id == completedId);
            var r2Ver = dto2.PagedTimeline.Items.Single(i => i.Id == verifiedId);
            var r2Canc = dto2.PagedTimeline.Items.Single(i => i.Id == cancelledId);
            Assert.That(dto2.AsOfDate, Is.EqualTo(new DateOnly(2026, 11, 24)));
            Assert.That(r2Sched.IsDue, Is.False);
            Assert.That(r2Sched.IsOverdue, Is.True);
            Assert.That(r2Sched.OperationalState, Is.EqualTo("Overdue"));
            Assert.That(r2Comp.OperationalState, Is.EqualTo("WaitingVerification"));
            Assert.That(r2Ver.OperationalState, Is.EqualTo("Normal"));
            Assert.That(r2Canc.OperationalState, Is.EqualTo("Normal"));

            var sSched = dtoSingle!.PagedTimeline.Items.Single(i => i.Id == scheduledId);
            Assert.That(dtoSingle.AsOfDate, Is.EqualTo(new DateOnly(2026, 11, 23)),
                "Single request must retain asOfDate captured once at request start.");
            Assert.That(dtoSingle.SummaryMetrics.DueCount, Is.EqualTo(1));
            Assert.That(dtoSingle.SummaryMetrics.OverdueCount, Is.EqualTo(0));
            Assert.That(sSched.IsDue, Is.True);
            Assert.That(sSched.IsOverdue, Is.False);
            Assert.That(sSched.OperationalState, Is.EqualTo("Due"));
            Assert.That(utcReadsDuringSqlWindow, Is.EqualTo(0),
                "TimeProvider must not be re-read across summary and timeline SQL queries.");
        });
    }

    [Test]
    public async Task IT_SKD_023_UnauthenticatedRequests_Return401ProblemDetailsAcrossBothRoutes()
    {
        var orchardId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        _interceptor.Reset();

        using var noAuthOrchard = await _client.GetAsync($"/api/orchards/{orchardId}/care-schedule");
        using var noAuthSeason = await _client.GetAsync($"/api/crop-seasons/{seasonId}/care-schedule");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");
        using var invalidOrchard = await _client.GetAsync($"/api/orchards/{orchardId}/care-schedule");
        using var invalidSeason = await _client.GetAsync($"/api/crop-seasons/{seasonId}/care-schedule");

        HttpResponseMessage[] responses = [noAuthOrchard, noAuthSeason, invalidOrchard, invalidSeason];
        foreach (var resp in responses)
        {
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(resp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            var body = await resp.Content.ReadAsStringAsync();
            AssertProblemDetailsRoot(body, 401, "Auth.Unauthorized");
        }

        Assert.That(_interceptor.ReadCommands, Is.Empty);
    }

    [Test]
    public async Task IT_SKD_024_CooperativeRepresentativeRole_Returns403ForbiddenAcrossBothRoutes()
    {
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        _interceptor.Reset();

        using var orchardResp = await _client.GetAsync($"/api/orchards/{Guid.NewGuid()}/care-schedule");
        using var seasonResp = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}/care-schedule");
        var orchardBody = await orchardResp.Content.ReadAsStringAsync();
        var seasonBody = await seasonResp.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(orchardResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(orchardResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            AssertProblemDetailsRoot(orchardBody, 403, "Auth.Forbidden");

            Assert.That(seasonResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(seasonResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            AssertProblemDetailsRoot(seasonBody, 403, "Auth.Forbidden");

            Assert.That(_interceptor.ReadCommands, Is.Empty);
        });
    }

    [Test]
    public async Task IT_SKD_025_ForeignAndMissingOrchardOrSeason_MaskedWithIdentical404ProblemDetails()
    {
        var (alphaToken, _, _, _, alphaOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, betaOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var alphaCtx = await SeedMasterContextAsync(alphaOwnerId);
        var betaCtx = await SeedMasterContextAsync(betaOwnerId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", alphaToken);

        using var foreignOrchardResp = await _client.GetAsync($"/api/orchards/{betaCtx.OrchardId}/care-schedule");
        using var missingOrchardResp = await _client.GetAsync($"/api/orchards/{Guid.NewGuid()}/care-schedule");
        using var foreignSeasonResp = await _client.GetAsync($"/api/crop-seasons/{betaCtx.SeasonAId}/care-schedule");
        using var missingSeasonResp = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}/care-schedule");
        using var crossSeasonOnCanonicalResp = await _client.GetAsync(
            $"/api/orchards/{alphaCtx.OrchardId}/care-schedule?cropSeasonId={betaCtx.SeasonAId}");

        var foreignOrchardBody = await foreignOrchardResp.Content.ReadAsStringAsync();
        var missingOrchardBody = await missingOrchardResp.Content.ReadAsStringAsync();
        var foreignSeasonBody = await foreignSeasonResp.Content.ReadAsStringAsync();
        var missingSeasonBody = await missingSeasonResp.Content.ReadAsStringAsync();
        var crossSeasonOnCanonicalBody = await crossSeasonOnCanonicalResp.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(foreignOrchardResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingOrchardResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            AssertProblemDetailsRoot(foreignOrchardBody, 404, "MemberOrchard.NotFound");
            AssertProblemDetailsRoot(missingOrchardBody, 404, "MemberOrchard.NotFound");

            Assert.That(foreignSeasonResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingSeasonResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(crossSeasonOnCanonicalResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            AssertProblemDetailsRoot(foreignSeasonBody, 404, "CropSeason.NotFound");
            AssertProblemDetailsRoot(missingSeasonBody, 404, "CropSeason.NotFound");
            AssertProblemDetailsRoot(crossSeasonOnCanonicalBody, 404, "CropSeason.NotFound");
        });
    }

    [Test]
    public async Task IT_SKD_026_SnapshotIsolationBoundary_ConcurrentWritesDoNotLeakIntoInFlightReaderSnapshot()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);
        var initialTaskDate = new DateOnly(2026, 11, 29);
        var rescheduledDate = new DateOnly(2026, 12, 10);

        using var readerStarted = new ManualResetEventSlim(false);
        using var writerCompleted = new ManualResetEventSlim(false);
        Exception? writerException = null;
        Guid insertedTask1Id = Guid.Empty;
        Guid insertedTask2Id = Guid.Empty;

        _interceptor.Reset();
        _interceptor.OnFirstSnapshotReaderExecuted = () =>
        {
            readerStarted.Set();
            if (!writerCompleted.Wait(TimeSpan.FromSeconds(15)))
            {
                throw new TimeoutException("Timed out waiting for concurrent writer to commit during snapshot test.");
            }
        };

        var readerTask = _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule");

        Assert.That(readerStarted.Wait(TimeSpan.FromSeconds(15)), Is.True,
            "Reader must acquire Snapshot transaction and execute its initial read.");

        try
        {
            using var writerScope = _factory.Services.CreateScope();
            var writerDb = writerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await writerDb.Zones.SingleAsync(z => z.Id == ctx.ZoneZ1Id);
            var seasonA = await writerDb.CropSeasons
                .Include(s => s.Zone)
                .Include(s => s.Stages)
                .SingleAsync(s => s.Id == ctx.SeasonAId);
            var stageA1 = seasonA.Stages.Single(s => s.Id == ctx.StageA1Id);

            var newTask1 = CareTask.CreateRoutine(
                ctx.OrchardId,
                seasonA.Id,
                stageA1.Id,
                CareTaskTargetScope.Zone,
                new DateOnly(2026, 11, 24),
                cropSeason: seasonA,
                cropSeasonStage: stageA1,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            var newTask2 = CareTask.CreateRoutine(
                ctx.OrchardId,
                seasonA.Id,
                stageA1.Id,
                CareTaskTargetScope.Zone,
                new DateOnly(2026, 11, 26),
                cropSeason: seasonA,
                cropSeasonStage: stageA1,
                targetZoneId: zone.Id,
                targetZone: zone).Value;

            var existingTask = await writerDb.CareTasks.SingleAsync(t => t.Id == ctx.TskN2Id);
            existingTask.Reschedule(rescheduledDate, FixedAsOfDate);

            await writerDb.CareTasks.AddRangeAsync(newTask1, newTask2);
            await writerDb.SaveChangesAsync();

            insertedTask1Id = newTask1.Id;
            insertedTask2Id = newTask2.Id;
        }
        catch (Exception ex)
        {
            writerException = ex;
        }
        finally
        {
            writerCompleted.Set();
        }

        using var snapshotResp = await readerTask;
        Assert.That(writerException, Is.Null, () => $"Concurrent writer failed: {writerException}");
        Assert.That(snapshotResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var snapshotDto = await snapshotResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(snapshotDto, Is.Not.Null);

        _interceptor.Reset();
        using var postCommitResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule");
        Assert.That(postCommitResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var postCommitDto = await postCommitResp.Content.ReadFromJsonAsync<CareScheduleResponse>(JsonOptions);
        Assert.That(postCommitDto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(snapshotDto!.SummaryMetrics.TotalItems, Is.EqualTo(9),
                "In-flight snapshot must exclude concurrent inserts committed after snapshot began.");
            Assert.That(snapshotDto.PagedTimeline.Metadata.TotalCount, Is.EqualTo(9));
            Assert.That(snapshotDto.PagedTimeline.Items, Has.Count.EqualTo(9));
            Assert.That(snapshotDto.PagedTimeline.Items.Any(i => i.Id == insertedTask1Id || i.Id == insertedTask2Id), Is.False);
            Assert.That(snapshotDto.PagedTimeline.Items.Single(i => i.Id == ctx.TskN2Id).ScheduledDate, Is.EqualTo(initialTaskDate),
                "In-flight snapshot must observe pre-reschedule execution date.");

            Assert.That(postCommitDto!.SummaryMetrics.TotalItems, Is.EqualTo(11),
                "Subsequent fresh request must reflect committed concurrent writes.");
            Assert.That(postCommitDto.PagedTimeline.Items.Any(i => i.Id == insertedTask1Id), Is.True);
            Assert.That(postCommitDto.PagedTimeline.Items.Any(i => i.Id == insertedTask2Id), Is.True);
            Assert.That(postCommitDto.PagedTimeline.Items.Single(i => i.Id == ctx.TskN2Id).ScheduledDate, Is.EqualTo(rescheduledDate));
        });
    }

    [Test]
    public async Task IT_SKD_027_SnapshotIsolationDisabled_FailsClosedWith503ConsistentReadUnavailable()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);
        var connectionString = CustomWebApplicationFactory.GetIntegrationConnectionString();
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString);

        try
        {
            await SetDatabaseSnapshotIsolationAsync(connectionString, enabled: false);

            using var failResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule");
            Assert.That(failResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(failResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

            var body = await failResp.Content.ReadAsStringAsync();
            AssertProblemDetailsRoot(body, 503, "CareSchedule.ConsistentReadUnavailable");
            Assert.That(body, Does.Contain("Consistent read snapshot isolation is unavailable."));
        }
        finally
        {
            await SetDatabaseSnapshotIsolationAsync(connectionString, enabled: true);
        }

        using var recoveryResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/care-schedule");
        Assert.That(recoveryResp.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "After restoring ALLOW_SNAPSHOT_ISOLATION ON, endpoint must recover cleanly.");
    }

    [Test]
    public async Task IT_SKD_028_ModelBindingInvalidTypesEmptyGuidsAndInvalidCareType_Return400PreDb()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var ctx = await SeedMasterContextAsync(ownerId);
        _interceptor.Reset();

        (string Url, string Field, string Code)[] cases =
        [
            ("/api/orchards/not-a-guid/care-schedule", "orchardId", "Common.InvalidInputType"),
            ("/api/crop-seasons/invalid-guid/care-schedule", "cropSeasonId", "Common.InvalidInputType"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?cropSeasonId=invalid-guid", "cropSeasonId", "Common.InvalidInputType"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?zoneId=bad-guid", "zoneId", "Common.InvalidInputType"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?stageId=not-a-guid", "stageId", "Common.InvalidInputType"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?pageNumber=abc", "pageNumber", "Common.InvalidInputType"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?pageSize=xyz", "pageSize", "Common.InvalidInputType"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?fromDate=2026-13-45", "fromDate", "Common.InvalidInputType"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?toDate=abc", "toDate", "Common.InvalidInputType"),
            ($"/api/orchards/{Guid.Empty}/care-schedule", "orchardId", "Common.OrchardId.Invalid"),
            ($"/api/crop-seasons/{Guid.Empty}/care-schedule", "cropSeasonId", "Common.CropSeasonId.Invalid"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?zoneId={Guid.Empty}", "zoneId", "Common.ZoneId.Invalid"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?stageId={Guid.Empty}", "stageId", "Common.StageId.Invalid"),
            ($"/api/orchards/{ctx.OrchardId}/care-schedule?careType=InvalidType", "careType", "CareSchedule.CareType.Invalid")
        ];

        foreach (var (url, field, code) in cases)
        {
            using var resp = await _client.GetAsync(url);
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"URL '{url}' must return 400.");
            Assert.That(resp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            var body = await resp.Content.ReadAsStringAsync();
            AssertValidationProblemDetails(body, field, code);
        }

        Assert.That(_interceptor.ScheduleReadCommands, Is.Empty, "Invalid types/empty GUIDs/invalid careType must block before SQL execution.");
    }

    private static async Task SetDatabaseSnapshotIsolationAsync(string connectionString, bool enabled)
    {
        SqlConnection.ClearAllPools();
        var ct = TestContext.CurrentContext.CancellationToken;
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        connectionString = new SqlConnectionStringBuilder(connectionString) { Pooling = false, ConnectRetryCount = 0 }.ConnectionString;
#endif
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        await IntegrationTestSetup.VerifyDropDdlTargetAsync(conn, ct);
#endif
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = enabled
            ? "ALTER DATABASE CURRENT SET ALLOW_SNAPSHOT_ISOLATION ON;"
            : "ALTER DATABASE CURRENT SET ALLOW_SNAPSHOT_ISOLATION OFF;";
        await cmd.ExecuteNonQueryAsync(ct);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        await IntegrationTestSetup.VerifyDropDdlTargetAsync(conn, ct);
#endif
        SqlConnection.ClearAllPools();
    }

    private static void AssertProblemDetailsRoot(string rawBody, int expectedStatus, string expectedErrorCode)
    {
        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(expectedStatus));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
            Assert.That(root.GetProperty("traceId").GetString(), Is.Not.Null.And.Not.Empty);
        });
    }

    private static void AssertValidationProblemDetails(string rawBody, string expectedField, string expectedCode)
    {
        AssertProblemDetailsRoot(rawBody, 400, "Common.ValidationFailed");

        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;
        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var matching = validationErrors.FirstOrDefault(e =>
            string.Equals(e.GetProperty("field").GetString(), expectedField, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(e.GetProperty("code").GetString(), expectedCode, StringComparison.Ordinal));

        Assert.That(matching.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Expected validationError with field='{expectedField}' and code='{expectedCode}' in: {rawBody}");
    }

    private static Polygon Square(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static void SetExpectedDate(ExpectedCare expectedCare, DateOnly newDate)
    {
        expectedCare.UpdateDate(newDate);
    }

    private static ExpectedCare AddStageExpectedCare(CropSeasonStage stage, Guid careActionId, DateOnly expectedDate)
    {
        return (ExpectedCare)typeof(CropSeasonStage)
            .GetMethod("AddExpectedCare", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(stage, [careActionId, expectedDate, CareEnforcementLevel.Mandatory, null, CareAction.DefaultAllowedToleranceDays])!;
    }

    private static void SetEntityId(object entity, Guid id)
    {
        typeof(BaseEntity<Guid>)
            .GetProperty(nameof(BaseEntity<Guid>.Id))!
            .SetValue(entity, id);
    }

    private static void SetPlantNav(Plant plant, PlantPosition position, PlantingRow row, Zone zone)
    {
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.PlantingRow))!.SetValue(position, row);
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.Zone))!.SetValue(row, zone);
        typeof(Plant).GetProperty(nameof(Plant.PlantPosition))!.SetValue(plant, position);
    }

    private sealed record MasterAgriculturalContext(
        Guid OrchardId,
        Guid ZoneZ1Id,
        Guid ZoneZ2Id,
        Guid SeasonAId,
        Guid StageA1Id,
        Guid SeasonBId,
        Guid SeasonCId,
        Guid TskB1Id,
        Guid TskB2Id,
        Guid TskA1_1Id,
        Guid ExpA1_1Id,
        Guid TskC1_1Id,
        Guid TskA1_2Id,
        Guid TskN1Id,
        Guid ExpC1_1Id,
        Guid TskN2Id,
        Guid ExpA2_1Id,
        Guid ExpB1Id);

    private async Task<MasterAgriculturalContext> SeedMasterContextAsync(Guid ownerId)
    {
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var plantZ1 = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seeded.PlantId);
        var zoneZ1 = plantZ1.PlantPosition!.PlantingRow!.Zone!;
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var zoneZ2LegacyCode = ($"Z2_{suffix}").Trim().ToUpperInvariant();
        var zoneZ2 = Zone.Create(seeded.OrchardId, "South Zone", Square(106.5, 10.5, 106.7, 10.7));
        var rowZ2LegacyCode = ($"R2_{suffix}").Trim().ToUpperInvariant();
        var rowZ2 = PlantingRow.Create(zoneZ2.Id, "Row Z2",
            GeometryFactory.CreateLineString([new Coordinate(106.52, 10.52), new Coordinate(106.68, 10.68)]));
        var posZ2 = PlantPosition.Create(rowZ2.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.55, 10.55)));
        var plantZ2 = Plant.Create(posZ2.Id, seeded.VarietyId, FixedAsOfDate.AddDays(-30), FixedAsOfDate).Value;

        var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, new DateOnly(2026, 10, 1), 1).Value;
        var lStageA = lifecycle.AddLifecycleStage(1, "Vegetative").Value;
        var sStageA1 = lStageA.AddSeasonalStage(1, "Stage A1").Value;
        var actA1 = sStageA1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null).Value;
        var actA2 = sStageA1.AddCareAction("Fertilizing", CareActionRecurrence.Recurring, 14, null).Value;
        var actA3 = sStageA1.AddCareAction("Weeding", CareActionRecurrence.Recurring, 10, null).Value;

        var sStageA2 = lStageA.AddSeasonalStage(2, "Stage A2").Value;
        var actA2_1 = sStageA2.AddCareAction("Dormant Pruning", CareActionRecurrence.Recurring, 30, null).Value;

        var lStageC = lifecycle.AddLifecycleStage(2, "Fruiting").Value;
        var sStageC1 = lStageC.AddSeasonalStage(1, "Stage C1").Value;
        var actC1 = sStageC1.AddCareAction("Basal Dressing", CareActionRecurrence.OneTime, null, "Bud break").Value;

        db.Zones.Add(zoneZ2);
        db.Entry(zoneZ2).SetLegacyCatalogCode("ZoneCode", zoneZ2LegacyCode);
        db.PlantingRows.Add(rowZ2);
        db.Entry(rowZ2).SetLegacyCatalogCode("RowCode", rowZ2LegacyCode);
        db.PlantPositions.Add(posZ2);
        db.Plants.Add(plantZ2);
        db.VarietyLifecycles.Add(lifecycle);

        // 1. Save & close Season B first so Season A can become Active on (Zone Z1, Variety 1).
        var seasonB = CropSeason.Create(
            zoneZ1.Id,
            seeded.VarietyId,
            lStageA.Id,
            lifecycle.Id,
            sStageA1.Id,
            $"Season B {suffix}",
            new DateOnly(2026, 10, 1),
            baselineLifecycle: lifecycle,
            zone: zoneZ1).Value;
        seasonB.ApplyCarePlan(lifecycle, new DateOnly(2026, 10, 1));
        var stageB1 = seasonB.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var expB1 = stageB1.ExpectedCares.First(e => e.CareActionId == actA1.Id);
        SetExpectedDate(expB1, new DateOnly(2026, 11, 1));

        var firstClosedSeasonTask = CareTask.CreateRoutine(
            seeded.OrchardId,
            seasonB.Id,
            stageB1.Id,
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 1),
            cropSeason: seasonB,
            cropSeasonStage: stageB1,
            expectedCareId: expB1.Id,
            expectedCare: expB1,
            targetZoneId: zoneZ1.Id,
            targetZone: zoneZ1);
        Assert.That(firstClosedSeasonTask.IsSuccess, Is.True, firstClosedSeasonTask.Error.Code);
        var tskB1 = firstClosedSeasonTask.Value;
        var secondClosedSeasonTask = CareTask.CreateRoutine(
            seeded.OrchardId,
            seasonB.Id,
            stageB1.Id,
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 2),
            cropSeason: seasonB,
            cropSeasonStage: stageB1,
            expectedCareId: expB1.Id,
            expectedCare: expB1,
            targetZoneId: zoneZ1.Id,
            targetZone: zoneZ1);
        Assert.That(secondClosedSeasonTask.IsSuccess, Is.True, secondClosedSeasonTask.Error.Code);
        var tskB2 = secondClosedSeasonTask.Value;

        db.CropSeasons.Add(seasonB);
        await db.CareTasks.AddRangeAsync(tskB1, tskB2);
        db.Entry(tskB1).Property(t => t.Status).CurrentValue = CareTaskStatus.Verified;
        db.Entry(tskB2).Property(t => t.Status).CurrentValue = CareTaskStatus.Cancelled;
        seasonB.CloseSeason(new DateOnly(2026, 11, 5), allTasksFinishedOrCancelled: true);
        await db.SaveChangesAsync();

        // 2. Seed Active Season A (Zone Z1), Active Season C (Zone Z2), and null-season tasks.
        var seasonA = CropSeason.Create(
            zoneZ1.Id,
            seeded.VarietyId,
            lStageA.Id,
            lifecycle.Id,
            sStageA1.Id,
            $"Season A {suffix}",
            new DateOnly(2026, 11, 1),
            baselineLifecycle: lifecycle,
            zone: zoneZ1).Value;
        seasonA.ApplyCarePlan(lifecycle, new DateOnly(2026, 11, 1));
        var stageA1 = seasonA.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var stageA2 = seasonA.Stages.Single(s => s.Status == CropSeasonStageStatus.NotStarted);

        var expA1_1 = stageA1.ExpectedCares.Single(e => e.CareActionId == actA1.Id);
        var expA1_2 = stageA1.ExpectedCares.Single(e => e.CareActionId == actA2.Id);
        var expA1_3 = stageA1.ExpectedCares.Single(e => e.CareActionId == actA3.Id);
        SetExpectedDate(expA1_1, new DateOnly(2026, 11, 20));
        SetExpectedDate(expA1_2, new DateOnly(2026, 11, 10));
        SetExpectedDate(expA1_3, new DateOnly(2026, 11, 22));

        var expA2_1 = AddStageExpectedCare(stageA2, actA2_1.Id, new DateOnly(2026, 11, 24));

        var tskA1_1 = CareTask.CreateRoutine(
            seeded.OrchardId,
            seasonA.Id,
            stageA1.Id,
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 10),
            cropSeason: seasonA,
            cropSeasonStage: stageA1,
            expectedCareId: expA1_2.Id,
            expectedCare: expA1_2,
            targetZoneId: zoneZ1.Id,
            targetZone: zoneZ1).Value;

        var tskA1_2 = CareTask.CreateRoutine(
            seeded.OrchardId,
            seasonA.Id,
            stageA1.Id,
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 22),
            cropSeason: seasonA,
            cropSeasonStage: stageA1,
            expectedCareId: expA1_3.Id,
            expectedCare: expA1_3,
            targetZoneId: zoneZ1.Id,
            targetZone: zoneZ1).Value;

        var seasonC = CropSeason.Create(
            zoneZ2.Id,
            seeded.VarietyId,
            lStageC.Id,
            lifecycle.Id,
            sStageC1.Id,
            $"Season C {suffix}",
            new DateOnly(2026, 11, 1),
            baselineLifecycle: lifecycle,
            zone: zoneZ2).Value;
        seasonC.ApplyCarePlan(
            lifecycle,
            new DateOnly(2026, 11, 1),
            new Dictionary<Guid, DateOnly> { [actC1.Id] = new DateOnly(2026, 11, 28) });
        var stageC1 = seasonC.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var expC1_1 = stageC1.ExpectedCares.Single(e => e.CareActionId == actC1.Id);

        var tskC1_1 = CareTask.CreateRoutine(
            seeded.OrchardId,
            seasonC.Id,
            stageC1.Id,
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 21),
            cropSeason: seasonC,
            cropSeasonStage: stageC1,
            expectedCareId: null,
            targetZoneId: zoneZ2.Id,
            targetZone: zoneZ2).Value;

        var findingZ2 = Finding.Create(
            seeded.OrchardId,
            new DateOnly(2026, 11, 20),
            InspectionScope.Zone,
            "Leaf observation Z2",
            affectedZoneId: zoneZ2.Id,
            affectedZone: zoneZ2).Value;
        var tskN1 = CareTask.CreateCorrective(
            seeded.OrchardId,
            findingZ2.Id,
            "Spot spray Z2",
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 23),
            finding: findingZ2,
            targetZoneId: zoneZ2.Id,
            targetZone: zoneZ2).Value;

        var findingZ1 = Finding.Create(
            seeded.OrchardId,
            new DateOnly(2026, 11, 20),
            InspectionScope.Zone,
            "Leaf observation Z1",
            affectedZoneId: zoneZ1.Id,
            affectedZone: zoneZ1).Value;
        var tskN2 = CareTask.CreateCorrective(
            seeded.OrchardId,
            findingZ1.Id,
            "Spot spray Z1",
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 29),
            finding: findingZ1,
            targetZoneId: zoneZ1.Id,
            targetZone: zoneZ1).Value;

        await db.CropSeasons.AddRangeAsync(seasonA, seasonC);
        await db.Findings.AddRangeAsync(findingZ2, findingZ1);
        await db.CareTasks.AddRangeAsync(tskA1_1, tskA1_2, tskC1_1, tskN1, tskN2);
        db.Entry(tskA1_2).Property(t => t.Status).CurrentValue = CareTaskStatus.InProgress;
        db.Entry(tskC1_1).Property(t => t.Status).CurrentValue = CareTaskStatus.Completed;
        await db.SaveChangesAsync();

        return new MasterAgriculturalContext(
            seeded.OrchardId,
            zoneZ1.Id,
            zoneZ2.Id,
            seasonA.Id,
            stageA1.Id,
            seasonB.Id,
            seasonC.Id,
            tskB1.Id,
            tskB2.Id,
            tskA1_1.Id,
            expA1_1.Id,
            tskC1_1.Id,
            tskA1_2.Id,
            tskN1.Id,
            expC1_1.Id,
            tskN2.Id,
            expA2_1.Id,
            expB1.Id);
    }

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;
        private int _utcNowReadCount;

        public int UtcNowReadCount => Volatile.Read(ref _utcNowReadCount);

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public void ResetUtcNowReadCount() => Interlocked.Exchange(ref _utcNowReadCount, 0);

        public override DateTimeOffset GetUtcNow()
        {
            Interlocked.Increment(ref _utcNowReadCount);
            return _utcNow;
        }
    }

    private sealed class CareScheduleTestInterceptor(IHttpContextAccessor httpContextAccessor)
        : DbCommandInterceptor, ISaveChangesInterceptor, IDbTransactionInterceptor
    {
        private readonly object _sync = new();
        private int _snapshotFirstReaderFired;

        public List<string> ReadCommands { get; } = [];
        // Authenticated validation checks cover schedule queries after the password-change gate.
        public IEnumerable<string> ScheduleReadCommands => ReadCommands.Where(sql =>
            !sql.Contains("[MustChangePassword]", StringComparison.OrdinalIgnoreCase));

        public List<string> WriteCommands { get; } = [];
        public ConcurrentBag<IsolationLevel> ObservedIsolationLevels { get; } = [];
        public int SaveChangesCalls { get; private set; }
        public int MaxObservedTrackedEntities { get; private set; }
        public bool MeasurePagedReaderRows { get; set; }
        public int PagedQueryRowsRead { get; private set; }
        public Action? OnFirstSnapshotReaderExecuted { get; set; }

        private bool IsHttpRequest => httpContextAccessor.HttpContext is not null;

        public void Reset()
        {
            lock (_sync)
            {
                ReadCommands.Clear();
                WriteCommands.Clear();
                ObservedIsolationLevels.Clear();
                SaveChangesCalls = 0;
                MaxObservedTrackedEntities = 0;
                MeasurePagedReaderRows = false;
                PagedQueryRowsRead = 0;
                OnFirstSnapshotReaderExecuted = null;
                Interlocked.Exchange(ref _snapshotFirstReaderFired, 0);
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            ObserveCommand(command);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ObserveCommand(command);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result)
        {
            ObserveCommand(command);
            return result;
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            ObserveCommand(command);
            return ValueTask.FromResult(result);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (!IsHttpRequest)
            {
                return result;
            }

            ObserveTracker(eventData.Context);

            Action? callback = null;
            if (command.Transaction?.IsolationLevel == IsolationLevel.Snapshot &&
                Interlocked.CompareExchange(ref _snapshotFirstReaderFired, 1, 0) == 0)
            {
                callback = OnFirstSnapshotReaderExecuted;
            }

            callback?.Invoke();

            var executedResult = await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);

            if (MeasurePagedReaderRows &&
                command.CommandText.Contains("OFFSET", StringComparison.OrdinalIgnoreCase))
            {
                return new CountingDbDataReader(executedResult, () =>
                {
                    lock (_sync)
                    {
                        PagedQueryRowsRead++;
                    }
                });
            }

            return executedResult;
        }

        public override DbDataReader ReaderExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result)
        {
            if (IsHttpRequest)
            {
                ObserveTracker(eventData.Context);
            }

            return base.ReaderExecuted(command, eventData, result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            ObserveCommand(command, isNonQuery: true);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ObserveCommand(command, isNonQuery: true);
            return ValueTask.FromResult(result);
        }

        public ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(SavingChanges(eventData, result));
        }

        public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            if (IsHttpRequest)
            {
                lock (_sync)
                {
                    SaveChangesCalls++;
                }
            }

            return result;
        }

        public DbTransaction TransactionStarted(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result)
        {
            if (IsHttpRequest)
            {
                ObservedIsolationLevels.Add(result.IsolationLevel);
            }

            return result;
        }

        public ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(TransactionStarted(connection, eventData, result));
        }

        private void ObserveCommand(DbCommand command, bool isNonQuery = false)
        {
            if (!IsHttpRequest)
            {
                return;
            }

            var sql = command.CommandText;
            var commands = isNonQuery || IsWriteCommand(sql) ? WriteCommands : ReadCommands;
            lock (_sync)
            {
                commands.Add(sql);
            }
        }

        private void ObserveTracker(DbContext? context)
        {
            if (context is null)
            {
                return;
            }

            var count = context.ChangeTracker.Entries().Count(e =>
                e.Entity is CareTask or ExpectedCare or CropSeasonStage or CareAction or
                    VarietyLifecycle or Finding or Zone or PlantingRow or PlantPosition or Plant);
            lock (_sync)
            {
                if (count > MaxObservedTrackedEntities)
                {
                    MaxObservedTrackedEntities = count;
                }
            }
        }

        private static bool IsWriteCommand(string sql)
        {
            var trimmed = sql.TrimStart();
            return trimmed.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("MERGE", StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class CountingDbDataReader(DbDataReader inner, Action onRowRead) : DbDataReader
    {
        public override bool Read()
        {
            var hasRow = inner.Read();
            if (hasRow)
            {
                onRowRead();
            }

            return hasRow;
        }

        public override async Task<bool> ReadAsync(CancellationToken cancellationToken)
        {
            var hasRow = await inner.ReadAsync(cancellationToken);
            if (hasRow)
            {
                onRowRead();
            }

            return hasRow;
        }

        public override int FieldCount => inner.FieldCount;
        public override object this[int ordinal] => inner[ordinal];
        public override object this[string name] => inner[name];
        public override int RecordsAffected => inner.RecordsAffected;
        public override bool HasRows => inner.HasRows;
        public override bool IsClosed => inner.IsClosed;
        public override int Depth => inner.Depth;
        public override int VisibleFieldCount => inner.VisibleFieldCount;
        public override bool GetBoolean(int ordinal) => inner.GetBoolean(ordinal);
        public override byte GetByte(int ordinal) => inner.GetByte(ordinal);
        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
            => inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);
        public override char GetChar(int ordinal) => inner.GetChar(ordinal);
        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
            => inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);
        public override string GetDataTypeName(int ordinal) => inner.GetDataTypeName(ordinal);
        public override DateTime GetDateTime(int ordinal) => inner.GetDateTime(ordinal);
        public override decimal GetDecimal(int ordinal) => inner.GetDecimal(ordinal);
        public override double GetDouble(int ordinal) => inner.GetDouble(ordinal);
        public override IEnumerator GetEnumerator() => inner.GetEnumerator();
        public override Type GetFieldType(int ordinal) => inner.GetFieldType(ordinal);
        public override T GetFieldValue<T>(int ordinal) => inner.GetFieldValue<T>(ordinal);
        public override Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellationToken)
            => inner.GetFieldValueAsync<T>(ordinal, cancellationToken);
        public override float GetFloat(int ordinal) => inner.GetFloat(ordinal);
        public override Guid GetGuid(int ordinal) => inner.GetGuid(ordinal);
        public override short GetInt16(int ordinal) => inner.GetInt16(ordinal);
        public override int GetInt32(int ordinal) => inner.GetInt32(ordinal);
        public override long GetInt64(int ordinal) => inner.GetInt64(ordinal);
        public override string GetName(int ordinal) => inner.GetName(ordinal);
        public override int GetOrdinal(string name) => inner.GetOrdinal(name);
        public override DataTable? GetSchemaTable() => inner.GetSchemaTable();
        public override Stream GetStream(int ordinal) => inner.GetStream(ordinal);
        public override string GetString(int ordinal) => inner.GetString(ordinal);
        public override TextReader GetTextReader(int ordinal) => inner.GetTextReader(ordinal);
        public override object GetValue(int ordinal) => inner.GetValue(ordinal);
        public override int GetValues(object[] values) => inner.GetValues(values);
        public override bool IsDBNull(int ordinal) => inner.IsDBNull(ordinal);
        public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken)
            => inner.IsDBNullAsync(ordinal, cancellationToken);
        public override bool NextResult() => inner.NextResult();
        public override Task<bool> NextResultAsync(CancellationToken cancellationToken)
            => inner.NextResultAsync(cancellationToken);

        public override void Close() => inner.Close();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            await base.DisposeAsync();
        }
    }
}
