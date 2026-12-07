using System.Data.Common;
using System.Data.SqlTypes;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using Serilog.Core;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class CareTasksControllerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly DateTimeOffset FixedBaseUtc = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private SettableTimeProvider _timeProvider = null!;
    private CareTaskTestInterceptor _interceptor = null!;
    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _testFactory = null!;
    private InMemoryLogSink _requestLogs = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(FixedBaseUtc);
        _interceptor = new CareTaskTestInterceptor();
        _factory = new CustomWebApplicationFactory(timeProvider: _timeProvider);
    }

    [SetUp]
    public void SetUp()
    {
        _timeProvider.SetUtcNow(FixedBaseUtc);
        _interceptor.Reset();
        _requestLogs = new InMemoryLogSink();
        var observeRoutineFailure = TestContext.CurrentContext.Test.MethodName
            == nameof(CreateRoutine_CycleAdjustments_AllText_FallsBackToBaseline);
        _testFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_interceptor);
                services.AddSingleton<ILogEventSink>(_requestLogs);
                if (observeRoutineFailure)
                {
                    RequestFailureDiagnostics.Register(services, static context =>
                        HttpMethods.IsPost(context.Request.Method)
                        && string.Equals(context.Request.Path.Value, "/api/care-tasks", StringComparison.Ordinal));
                }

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
        _client = _testFactory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client.Dispose();
        await _testFactory.DisposeAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    #region R1: Authentication, Authorization, Validation, Multi-Tenancy Masking

    [Test]
    public async Task GetEndpoints_WhenUnauthenticated_ShouldReturn401Unauthorized()
    {
        var listResponse = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}");
        var detailResponse = await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}");

        Assert.Multiple(() =>
        {
            Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        });
    }

    [Test]
    public async Task GetEndpoints_WhenCallerHasNonOwnerRole_ShouldReturn403Forbidden()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var listResponse = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}");
        var detailResponse = await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}");

        Assert.Multiple(() =>
        {
            Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
    }

    [Test]
    public async Task GetPaged_WhenMemberOrchardIdIsEmpty_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/care-tasks?memberOrchardId=00000000-0000-0000-0000-000000000000");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public async Task GetPaged_WhenPageNumberIsInvalid_ShouldReturn400BadRequest(int pageNumber)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&pageNumber={pageNumber}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(0)]
    [TestCase(101)]
    public async Task GetPaged_WhenPageSizeIsOutOfRange_ShouldReturn400BadRequest(int pageSize)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&pageSize={pageSize}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetPaged_WhenFromDateGreaterThanToDate_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&fromDate=2026-11-20&toDate=2026-11-10");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetPaged_WhenPageOffsetOverflows_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        const int pageNumber = (int.MaxValue / 20) + 2;
        const int pageSize = 20;

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&pageNumber={pageNumber}&pageSize={pageSize}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetPaged_WhenOrchardIsMissing_ShouldReturn404NotFoundMasking()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var missingOrchardId = Guid.NewGuid();
        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={missingOrchardId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetPaged_WhenOrchardIsForeign_ShouldReturn404NotFoundMasking()
    {
        var (token1, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var foreignEnv = await SeedEnvironmentAsync(foreignOwnerId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={foreignEnv.OrchardId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound),
            "Querying foreign orchard must return 404 MemberOrchard.NotFound masking existence.");
    }

    [Test]
    public async Task GetPaged_WhenDifferentOwnersExist_ShouldIsolateTasksToRequestedOrchard()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, otherOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env1 = await SeedEnvironmentAsync(ownerId);
        var env2 = await SeedEnvironmentAsync(otherOwnerId);

        var today = _timeProvider.GetVietnamToday();
        var task1 = await SeedRoutineTaskAsync(env1, CareTaskTargetScope.Zone, today.AddDays(1));
        var task2 = await SeedRoutineTaskAsync(env2, CareTaskTargetScope.Zone, today.AddDays(2));

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env1.OrchardId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items.Any(t => t.Id == task1.Id), Is.True, "Orchard 1 query must include task from Orchard 1.");
            Assert.That(paged.Items.Any(t => t.Id == task2.Id), Is.False, "Orchard 1 query must never include task from Orchard 2.");
        });
    }

    [Test]
    public async Task GetById_WhenIdIsEmpty_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/care-tasks/00000000-0000-0000-0000-000000000000");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetById_WhenTaskIsMissing_ShouldReturn404NotFoundMasking()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var missingTaskId = Guid.NewGuid();
        var response = await _client.GetAsync($"/api/care-tasks/{missingTaskId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetById_WhenTaskIsForeign_ShouldReturn404NotFoundMasking()
    {
        var (token1, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var foreignEnv = await SeedEnvironmentAsync(foreignOwnerId);
        var today = _timeProvider.GetVietnamToday();
        var foreignTask = await SeedRoutineTaskAsync(foreignEnv, CareTaskTargetScope.Zone, today.AddDays(1));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        var response = await _client.GetAsync($"/api/care-tasks/{foreignTask.Id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound),
            "Querying foreign task must return 404 CareTask.NotFound masking ownership.");
    }

    #endregion

    #region R2: List Query (GET 200) - Conjunction Filtering, Date Ranges, Stable Ties, Pagination Metadata, Empty Page

    [Test]
    public async Task GetPaged_WithConjunctionFilters_ShouldReturnFilteredTasks()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var matchDate = new DateOnly(2026, 11, 15);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        Guid secondSeasonId;
        Guid secondStageId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var fruitTypeId = await db.Varieties.Where(v => v.Id == env.VarietyId).Select(v => v.FruitTypeId).FirstAsync();
            var secondVariety = Variety.Create(fruitTypeId, $"Variety 2 {suffix}", "Second variety");
            db.Varieties.Add(secondVariety);
#if !NAME_KEY_DROP
            db.Entry(secondVariety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}");
#endif

            var secondLifecycleResult = VarietyLifecycle.Create(env.OrchardId, secondVariety.Id, matchDate, 1);
            Assert.That(secondLifecycleResult.IsSuccess, Is.True, () => $"Creating secondLifecycle failed: {secondLifecycleResult.Error.Code}");
            var secondLifecycle = secondLifecycleResult.Value;

            var secondLifecycleStageResult = secondLifecycle.AddLifecycleStage(10, "Productive");
            Assert.That(secondLifecycleStageResult.IsSuccess, Is.True, () => $"Adding lifecycle stage failed: {secondLifecycleStageResult.Error.Code}");
            var secondLifecycleStage = secondLifecycleStageResult.Value;

            var secondSeasonalStageResult = secondLifecycleStage.AddSeasonalStage(10, "Flowering");
            Assert.That(secondSeasonalStageResult.IsSuccess, Is.True, () => $"Adding seasonal stage failed: {secondSeasonalStageResult.Error.Code}");
            var secondSeasonalStage = secondSeasonalStageResult.Value;

            db.VarietyLifecycles.Add(secondLifecycle);

            var secondSeasonResult = CropSeason.Create(env.ZoneId, secondVariety.Id, secondLifecycleStage.Id, secondLifecycle.Id, secondSeasonalStage.Id,
                $"Season 2 {suffix}", matchDate, baselineLifecycle: secondLifecycle, zone: zone);
            Assert.That(secondSeasonResult.IsSuccess, Is.True, () => $"Creating secondSeason failed: {secondSeasonResult.Error.Code}");
            var secondSeason = secondSeasonResult.Value;

            var secondStageResult = secondSeason.AddStage(secondSeasonalStage.Id, 10, $"Stage 2 {suffix}", matchDate.AddDays(30));
            Assert.That(secondStageResult.IsSuccess, Is.True, () => $"Adding secondStage failed: {secondStageResult.Error.Code}");
            var secondStage = secondStageResult.Value;

            db.CropSeasons.Add(secondSeason);
            await db.SaveChangesAsync();

            secondSeasonId = secondSeason.Id;
            secondStageId = secondStage.Id;
        }

        // 1. Matching Task: RoutineCare, Scheduled, env.ZoneId, env.CropSeasonId, matchDate
        var matchedTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.Scheduled);

        // 2. Counter-example: Different Status (InProgress)
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.InProgress);

        // 3. Counter-example: Different Target Scope (Row)
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Row, matchDate, CareTaskStatus.Scheduled);

        // 4. Counter-example: Different Date (outside fromDate..toDate range)
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate.AddDays(10), CareTaskStatus.Scheduled);

        // 5. Counter-example: Different TaskType (Corrective via genuine domain factory)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var findingResult = Finding.Create(env.OrchardId, matchDate, InspectionScope.Zone, "Leaf spot observation",
                affectedZoneId: env.ZoneId, affectedZone: zone);
            Assert.That(findingResult.IsSuccess, Is.True, () => $"Creating finding failed: {findingResult.Error.Code}");
            var finding = findingResult.Value;

            var correctiveTaskResult = CareTask.CreateCorrective(env.OrchardId, finding.Id, "Apply bio-fungicide treatment",
                CareTaskTargetScope.Zone, matchDate, finding: finding, targetZoneId: env.ZoneId, targetZone: zone);
            Assert.That(correctiveTaskResult.IsSuccess, Is.True, () => $"Creating corrective task failed: {correctiveTaskResult.Error.Code}");
            var correctiveTask = correctiveTaskResult.Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(correctiveTask);
            await db.SaveChangesAsync();
        }

        // 6. Counter-example: Different CropSeason (RoutineCare in same zone with secondSeason)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var secondSeason = await db.CropSeasons
                .Include(s => s.Zone)
                .Include(s => s.Stages)
                .SingleAsync(s => s.Id == secondSeasonId);
            var secondStage = secondSeason.Stages.Single(s => s.Id == secondStageId);

            var secondSeasonTaskResult = CareTask.CreateRoutine(env.OrchardId, secondSeason.Id, secondStage.Id,
                CareTaskTargetScope.Zone, matchDate, cropSeason: secondSeason, cropSeasonStage: secondStage,
                targetZoneId: env.ZoneId, targetZone: zone);
            Assert.That(secondSeasonTaskResult.IsSuccess, Is.True, () => $"Creating secondSeason counter-example task failed: {secondSeasonTaskResult.Error.Code}");
            var secondSeasonTask = secondSeasonTaskResult.Value;

            db.CareTasks.Add(secondSeasonTask);
            await db.SaveChangesAsync();
        }

        var url = $"/api/care-tasks?memberOrchardId={env.OrchardId}" +
                  $"&status=Scheduled" +
                  $"&taskType=RoutineCare" +
                  $"&zoneId={env.ZoneId}" +
                  $"&cropSeasonId={env.CropSeasonId}" +
                  $"&fromDate=2026-11-14&toDate=2026-11-16";

        var response = await _client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items, Has.Count.EqualTo(1),
                "Conjunction filter must match exactly 1 task and exclude all 5 counter-examples (status, scope/zone, date, taskType, season).");
            Assert.That(paged.Items[0].Id, Is.EqualTo(matchedTask.Id));
            Assert.That(paged.Items[0].Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(paged.Items[0].TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(paged.Items[0].ExecutionDate, Is.EqualTo(matchDate));
        });
    }

    [Test]
    public async Task GetPaged_WithDateRange_ShouldBeInclusiveOfFromDateAndToDate()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);

        var fromDate = new DateOnly(2026, 11, 10);
        var midDate = new DateOnly(2026, 11, 15);
        var toDate = new DateOnly(2026, 11, 20);
        var afterDate = new DateOnly(2026, 11, 25);

        var taskFrom = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, fromDate);
        var taskMid = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, midDate);
        var taskTo = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, toDate);
        var taskAfter = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, afterDate);

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&fromDate=2026-11-10&toDate=2026-11-20");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        var ids = paged!.Items.Select(t => t.Id).ToHashSet();
        Assert.Multiple(() =>
        {
            Assert.That(ids.Contains(taskFrom.Id), Is.True, "fromDate must be inclusive.");
            Assert.That(ids.Contains(taskMid.Id), Is.True, "Intermediate date must be included.");
            Assert.That(ids.Contains(taskTo.Id), Is.True, "toDate must be inclusive.");
            Assert.That(ids.Contains(taskAfter.Id), Is.False, "Date after toDate must be excluded.");
        });
    }

    [Test]
    public async Task GetPaged_WhenExecutionDatesAreIdentical_ShouldOrderStablyByIdAscending()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var identicalDate = new DateOnly(2026, 11, 15);

        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, identicalDate);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, identicalDate);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, identicalDate);

        var page1Resp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=1&pageSize=2");
        Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var page1 = await page1Resp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(page1, Is.Not.Null);
        Assert.That(page1!.Items, Has.Count.EqualTo(2));

        var firstGuid = new SqlGuid(page1.Items[0].Id);
        var secondGuid = new SqlGuid(page1.Items[1].Id);
        Assert.That(firstGuid.CompareTo(secondGuid), Is.LessThan(0),
            "Identical execution dates must be stably sorted by Id ASC.");

        var page2Resp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=2&pageSize=2");
        Assert.That(page2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var page2 = await page2Resp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(page2, Is.Not.Null);
        Assert.That(page2!.Items, Has.Count.EqualTo(1));

        var page1Ids = page1.Items.Select(t => t.Id).ToHashSet();
        Assert.That(page1Ids.Contains(page2.Items[0].Id), Is.False,
            "Page 1 and Page 2 must be strictly disjoint, confirming deterministic pagination.");
    }

    [Test]
    public async Task GetPaged_PaginationMetadataAndEmptyPageBeyondCount_ShouldReturnAccurateMetadataWithoutClamping()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2));
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(3));

        var page1Resp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=1&pageSize=2");
        var page1 = await page1Resp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(page1, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(page1!.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(page1.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(page1.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page1.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page1.Metadata.HasPreviousPage, Is.False);
            Assert.That(page1.Metadata.HasNextPage, Is.True);
            Assert.That(page1.Items, Has.Count.EqualTo(2));
        });

        var overflowResp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=999&pageSize=2");
        Assert.That(overflowResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var overflow = await overflowResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(overflow, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(overflow!.Metadata.PageNumber, Is.EqualTo(999), "Page number must not be clamped.");
            Assert.That(overflow.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(overflow.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(overflow.Metadata.HasPreviousPage, Is.True);
            Assert.That(overflow.Metadata.HasNextPage, Is.False);
            Assert.That(overflow.Items, Is.Empty, "High page number must return empty items list.");
        });
    }

    #endregion

    #region R3: Overdue Status Evaluation & IsOverdueOnly Filter

    [Test]
    public async Task GetPaged_OverdueCondition_EvaluatesScheduledAndInProgressPastExecutionDateAgainstVietnamDate()
    {
        var (token, username, _, password, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        // 1. Past + Scheduled -> IsOverdue = true
        var pastScheduled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.Scheduled);

        // 2. Past + InProgress -> IsOverdue = true
        var pastInProgress = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.InProgress);

        // 3. Today + Scheduled -> IsOverdue = false
        var todayScheduled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today, CareTaskStatus.Scheduled);

        // 4. Future + Scheduled -> IsOverdue = false
        var futureScheduled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Scheduled);

        // 5. Past + Completed -> IsOverdue = false (terminal status never overdue)
        var pastCompleted = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-3), CareTaskStatus.Completed);

        // 6. Past + Cancelled -> IsOverdue = false (terminal status never overdue)
        var pastCancelled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-3), CareTaskStatus.Cancelled);

        // 7. Past + Verified -> IsOverdue = false (terminal status never overdue)
        var pastVerified = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-3), CareTaskStatus.Verified);

        var listResponse = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&pageSize=50");
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await listResponse.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        var itemsById = paged!.Items.ToDictionary(t => t.Id);

        Assert.Multiple(() =>
        {
            Assert.That(itemsById[pastScheduled.Id].IsOverdue, Is.True, "Past Scheduled task must be overdue.");
            Assert.That(itemsById[pastInProgress.Id].IsOverdue, Is.True, "Past InProgress task must be overdue.");
            Assert.That(itemsById[todayScheduled.Id].IsOverdue, Is.False, "Today task must not be overdue.");
            Assert.That(itemsById[futureScheduled.Id].IsOverdue, Is.False, "Future task must not be overdue.");
            Assert.That(itemsById[pastCompleted.Id].IsOverdue, Is.False, "Completed task must never be overdue.");
            Assert.That(itemsById[pastCancelled.Id].IsOverdue, Is.False, "Cancelled task must never be overdue.");
            Assert.That(itemsById[pastVerified.Id].IsOverdue, Is.False, "Verified task must never be overdue.");
        });

        // Verify Detail query overdue evaluation
        var detailPastResp = await _client.GetAsync($"/api/care-tasks/{pastScheduled.Id}");
        Assert.That(detailPastResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailPast = await detailPastResp.Content.ReadFromJsonAsync<CareTaskDetailDto>(JsonOptions);
        Assert.That(detailPast!.IsOverdue, Is.True, "Detail query for past Scheduled task must be overdue.");

        var detailTodayResp = await _client.GetAsync($"/api/care-tasks/{todayScheduled.Id}");
        Assert.That(detailTodayResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailToday = await detailTodayResp.Content.ReadFromJsonAsync<CareTaskDetailDto>(JsonOptions);
        Assert.That(detailToday!.IsOverdue, Is.False, "Detail query for today Scheduled task must not be overdue.");

        // Exact boundary transition around UTC 17:00:00 (+07:00 Vietnam midnight)
        // Advance clock to transition window (16:59:50 UTC) and acquire fresh bearer token
        _timeProvider.SetUtcNow(new DateTimeOffset(today.Year, today.Month, today.Day, 16, 59, 50, TimeSpan.Zero));
        var boundaryLoginResp = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(boundaryLoginResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var boundaryAuth = await boundaryLoginResp.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(boundaryAuth, Is.Not.Null);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", boundaryAuth!.AccessToken);

        // 1. Before midnight VN: 16:59:59 UTC (VN: 23:59:59 of today)
        _timeProvider.SetUtcNow(new DateTimeOffset(today.Year, today.Month, today.Day, 16, 59, 59, TimeSpan.Zero));
        var detailRespBefore = await _client.GetAsync($"/api/care-tasks/{todayScheduled.Id}");
        Assert.That(detailRespBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailBefore = await detailRespBefore.Content.ReadFromJsonAsync<CareTaskDetailDto>(JsonOptions);
        Assert.That(detailBefore!.IsOverdue, Is.False, "At 16:59:59 UTC, task scheduled for today in Vietnam must not be overdue.");

        var listRespBefore = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&pageSize=50");
        Assert.That(listRespBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var listBefore = await listRespBefore.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(listBefore!.Items.Single(x => x.Id == todayScheduled.Id).IsOverdue, Is.False);

        var overdueFilterBefore = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        Assert.That(overdueFilterBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overdueListBefore = await overdueFilterBefore.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(overdueListBefore!.Items.Any(x => x.Id == todayScheduled.Id), Is.False,
            "At 16:59:59 UTC, today's scheduled task must not appear in isOverdueOnly.");

        // 2. After midnight VN: 17:00:01 UTC (VN: 00:00:01 of tomorrow)
        _timeProvider.SetUtcNow(new DateTimeOffset(today.Year, today.Month, today.Day, 17, 0, 1, TimeSpan.Zero));
        var detailRespAfter = await _client.GetAsync($"/api/care-tasks/{todayScheduled.Id}");
        Assert.That(detailRespAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailAfter = await detailRespAfter.Content.ReadFromJsonAsync<CareTaskDetailDto>(JsonOptions);
        Assert.That(detailAfter!.IsOverdue, Is.True, "At 17:00:01 UTC, task scheduled for previous Vietnam day must be overdue.");

        var listRespAfter = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&pageSize=50");
        Assert.That(listRespAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var listAfter = await listRespAfter.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(listAfter!.Items.Single(x => x.Id == todayScheduled.Id).IsOverdue, Is.True);

        var overdueFilterAfter = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        Assert.That(overdueFilterAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overdueListAfter = await overdueFilterAfter.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(overdueListAfter!.Items.Any(x => x.Id == todayScheduled.Id), Is.True,
            "At 17:00:01 UTC, task scheduled for previous day must appear in isOverdueOnly.");
    }

    [Test]
    public async Task GetPaged_WithIsOverdueOnly_ShouldReturnOnlyOverdueTasks()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        var overdueTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today, CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.Completed);

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items, Has.Count.EqualTo(1));
            Assert.That(paged.Items[0].Id, Is.EqualTo(overdueTask.Id));
            Assert.That(paged.Items[0].IsOverdue, Is.True);
        });
    }

    #endregion

    #region R4: Detail Query (GET 200) - Projections, Resource Shortages, Specific Plants, Secrecy, Read-No-Write, SQL Structure

    [Test]
    public async Task GetById_WithNestedResources_ShouldProjectToolAndMaterialShortagesAccurately()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var now = _timeProvider.GetUtcNow();

        // Seed 2 tasks reserving shared items to ensure own reservation != pool reservation:
        // 1. Tool: Purchase quantity = 6
        //    otherTask plans 2 -> reserves 2 (available drops to 4, pool reserved = 2)
        //    targetTask plans 5 -> reserves 4 (own = 4, pool reserved = 6). own (4) != pool (6)!
        //    Shortage = Planned (5) - own Reserved (4) = 1.
        // 2. Material Deficit: OnHand = 12
        //    otherTask plans 6 -> reserves 6 (pool reserved = 6)
        //    targetTask plans 10 -> reserves 10 (own = 10, pool reserved = 16). own (10) != pool (16)!
        //    MaterialAvailable = 12 - 16 = -4. Shortage = max(0, -(-4)) = 4.
        // 3. Material Sufficient: OnHand = 20
        //    targetTask plans 5 -> reserves 5 (own = 5). Available = 20 - 5 = 15 >= 0.
        //    Shortage = max(0, -15) = 0 (clamped to 0, IsShortage = false).

        var otherTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2));
        var targetTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var materialDeficit = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            tool.RecordToolPurchase(3, 150000m, now);
            materialDeficit.RecordStockReceipt(5m, 50000m, now);

            var kgUnit = await db.Units.SingleAsync(u => u.Id == materialDeficit.StockUnitId);
            var materialSufficient = InventoryItem.CreateConsumableMaterial(env.OrchardId, $"Phân bón đủ {Guid.NewGuid():N}[..8]", kgUnit.Id).Value;
            materialSufficient.RecordStockReceipt(20m, 60000m, now);
            db.InventoryItems.Add(materialSufficient);

            var dbOther = await db.CareTasks.SingleAsync(t => t.Id == otherTask.Id);
            var dbTarget = await db.CareTasks.SingleAsync(t => t.Id == targetTask.Id);

            dbOther.AddPlannedResource(tool, 2m, now);
            dbOther.AddPlannedResource(materialDeficit, 6m, now);

            dbTarget.AddPlannedResource(tool, 5m, now);
            dbTarget.AddPlannedResource(materialDeficit, 10m, now);
            dbTarget.AddPlannedResource(materialSufficient, 5m, now);

            foreach (var r in dbOther.Resources.Concat(dbTarget.Resources))
            {
                db.Entry(r).State = EntityState.Added;
            }

            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/care-tasks/{targetTask.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detail = await response.Content.ReadFromJsonAsync<CareTaskDetailDto>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(detail!.Id, Is.EqualTo(targetTask.Id));
            Assert.That(Convert.FromBase64String(detail.RowVersion), Has.Length.EqualTo(8));
            Assert.That(detail.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(detail.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(detail.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(detail.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Personal));
            Assert.That(detail.CropSeasonId, Is.EqualTo(env.CropSeasonId));
            Assert.That(detail.CropSeasonStageId, Is.EqualTo(env.CropSeasonStageId));
            Assert.That(detail.Notes, Is.Null);
            Assert.That(detail.WorkInstructions, Is.Null);
            Assert.That(detail.FindingId, Is.Null);
            Assert.That(detail.ChosenTreatment, Is.Null);
            Assert.That(detail.CycleIntervalDays, Is.Null);
            Assert.That(detail.SpecificPlantIds, Is.Empty);
            Assert.That(detail.Resources, Has.Count.EqualTo(3));
        });

        var toolResource = detail.Resources.Single(r => r.ItemType == InventoryItemType.ReusableTool);
        var materialDeficitResource = detail.Resources.Single(r => r.ItemType == InventoryItemType.ConsumableMaterial && r.ShortageQuantity == 4m);
        var materialSufficientResource = detail.Resources.Single(r => r.ItemType == InventoryItemType.ConsumableMaterial && r.ShortageQuantity == 0m);

        Assert.Multiple(() =>
        {
            // Tool: own reservation = 4 (pool = 6), shortage = 5 - 4 = 1
            Assert.That(toolResource.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(toolResource.ReservedQuantity, Is.EqualTo(4m), "Must project own reserved quantity (4), not pool reserved (6).");
            Assert.That(toolResource.IsShortage, Is.True);
            Assert.That(toolResource.ShortageQuantity, Is.EqualTo(1m));

            // Material Deficit: own reservation = 10 (pool = 16), shortage = 16 - 12 = 4
            Assert.That(materialDeficitResource.PlannedQuantity, Is.EqualTo(10m));
            Assert.That(materialDeficitResource.ReservedQuantity, Is.EqualTo(10m));
            Assert.That(materialDeficitResource.IsShortage, Is.True);
            Assert.That(materialDeficitResource.ShortageQuantity, Is.EqualTo(4m),
                "Material shortage must be calculated against total pool reservation (16 - 12 = 4).");

            // Material Sufficient: shortage = 0 clamped
            Assert.That(materialSufficientResource.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(materialSufficientResource.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(materialSufficientResource.IsShortage, Is.False);
            Assert.That(materialSufficientResource.ShortageQuantity, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task GetById_WithSpecificPlantsTargetScope_ShouldProjectSpecificPlantIds()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var secondPlant = await SeedSecondPlantInSameZoneAsync(env);
        var today = _timeProvider.GetVietnamToday();

        var specificTask = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.SpecificPlants,
            today.AddDays(1),
            specificPlants: [env.Plant, secondPlant]);

        var response = await _client.GetAsync($"/api/care-tasks/{specificTask.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detail = await response.Content.ReadFromJsonAsync<CareTaskDetailDto>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(detail!.TargetScope, Is.EqualTo(CareTaskTargetScope.SpecificPlants));
            Assert.That(detail.SpecificPlantIds, Has.Count.EqualTo(2));
            Assert.That(detail.SpecificPlantIds, Does.Contain(env.PlantId));
            Assert.That(detail.SpecificPlantIds, Does.Contain(secondPlant.Id));
        });
    }

    [Test]
    public async Task GetEndpoints_SerializedResponse_ShouldNotExposeWorkerInvitationTokensClientIpOrAuditFields()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            dbTask.UpdateDetails(null, null, CareTaskExecutionMethod.Worker);
            dbTask.ActivateInvitation("mock_token_hash", "mock_protected_token");
            await db.SaveChangesAsync();
        }

        var listResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}");
        Assert.That(listResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), "List endpoint must return 200 OK before secrecy assertion.");
        var rawListJson = await listResp.Content.ReadAsStringAsync();

        var detailResp = await _client.GetAsync($"/api/care-tasks/{task.Id}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), "Detail endpoint must return 200 OK before secrecy assertion.");
        var rawDetailJson = await detailResp.Content.ReadAsStringAsync();

        string[] forbiddenKeys =
        [
            "invitationToken", "InvitationToken",
            "protectedToken", "ProtectedToken",
            "tokenHash", "TokenHash",
            "invitationTokenHash", "InvitationTokenHash",
            "invitationProtectedToken", "InvitationProtectedToken",
            "clientIp", "ClientIp",
            "auditIp", "AuditIp",
            "createdBy", "CreatedBy"
        ];

        Assert.Multiple(() =>
        {
            foreach (var key in forbiddenKeys)
            {
                Assert.That(rawListJson, Does.Not.Contain($"\"{key}\""),
                    $"List JSON must not leak confidential field: {key}");
                Assert.That(rawDetailJson, Does.Not.Contain($"\"{key}\""),
                    $"Detail JSON must not leak confidential field: {key}");
            }
        });
    }

    [Test]
    public async Task GetEndpoints_ReadOnlyOperations_ShouldPerformZeroDatabaseWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var taskBefore = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(taskBefore.RowVersion);

        _interceptor.Reset();

        var listResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}");
        Assert.That(listResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detailResp = await _client.GetAsync($"/api/care-tasks/{task.Id}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var taskAfter = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var postRowVersion = Convert.ToBase64String(taskAfter.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.WriteCommands, Is.Empty,
                "Production read endpoints must never execute INSERT, UPDATE, or DELETE SQL commands in request context.");
            Assert.That(_interceptor.SaveChangesCalls, Is.EqualTo(0),
                "Production read endpoints must never invoke SaveChanges in request context.");
            Assert.That(postRowVersion, Is.EqualTo(initialRowVersion),
                "Read operations must never mutate entity row versions.");
        });
    }

    [Test]
    public async Task GetPagedQuery_SqlTranslation_ShouldUseOffsetFetchAndAvoidSelectStar()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        _interceptor.Reset();

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=2&pageSize=10");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paginatedQuery = _interceptor.ReadCommands.FirstOrDefault(cmd =>
            cmd.Contains("CareTasks", StringComparison.OrdinalIgnoreCase) &&
            cmd.Contains("OFFSET", StringComparison.OrdinalIgnoreCase));

        Assert.That(paginatedQuery, Is.Not.Null,
            "Production ICareTaskQueries.GetPagedAsync must execute SQL containing OFFSET and FETCH NEXT.");

        Assert.Multiple(() =>
        {
            Assert.That(paginatedQuery, Does.Contain("OFFSET").And.Contain("FETCH NEXT"),
                "Production SQL query must translate to SQL Server OFFSET ... ROWS FETCH NEXT ... ROWS ONLY.");
            Assert.That(paginatedQuery, Does.Not.Contain("SELECT *"),
                "Production SQL query projection must avoid SELECT * and project only required DTO fields.");
        });
    }

    #endregion

    #region Slice 2 Offline Integration Test Oracles (W1-W6)

    #region W1 - Routine Creation, Ownership, Relations & Full Resource Matrix

    [Test]
    public async Task CreateRoutine_HappyPath_Returns201CreatedWithLocationAndDeferredRowVersion()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        var request = new CreateRoutineCareTaskRequestDto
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
                new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 },
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 5m }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/care-tasks", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var location = response.Headers.Location;
        Assert.That(location, Is.Not.Null);

        var body = await response.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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
        var reqValid = new CreateRoutineCareTaskRequestDto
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
        var validBody = await respValid.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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
        var reqForeign = new CreateRoutineCareTaskRequestDto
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
        var reqValid = new CreateRoutineCareTaskRequestDto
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
        var reqForeign = new CreateRoutineCareTaskRequestDto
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

        var reqClosedSeason = new CreateRoutineCareTaskRequestDto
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

        var reqInactiveStage = new CreateRoutineCareTaskRequestDto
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

        // Case A: Unmapped default InputProduct in orchard inventory succeeds with 0 auto-planned resources
        var unmappedInputProduct = InputProduct.Create($"Unmapped input {env.OrchardId:N}", "Fertilizer", "Bag");
        db.InputProducts.Add(unmappedInputProduct);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultInputProductId))!.SetValue(expectedCare.CareAction, unmappedInputProduct.Id);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultQuantity))!.SetValue(expectedCare.CareAction, 2m);
        await db.SaveChangesAsync();

        var reqMissingDefault = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = null
        };

        var respMissing = await _client.PostAsJsonAsync("/api/care-tasks", reqMissingDefault);
        Assert.That(respMissing.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var unmappedBody = await respMissing.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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

        var reqFractionalDefault = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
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

        var reqValidDefault = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = null
        };

        var respValid = await _client.PostAsJsonAsync("/api/care-tasks", reqValidDefault);
        Assert.That(respValid.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var validBody = await respValid.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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
            "executionDate": "{{tomorrow:yyyy-MM-dd}}",
            "executionMethod": "Personal",
            "cropSeasonId": "{{env.CropSeasonId}}",
            "cropSeasonStageId": "{{env.CropSeasonStageId}}",
            "expectedCareId": "{{expectedCare.Id}}"
        }
        """;
        var contentOmitted = new StringContent(jsonOmitted, Encoding.UTF8, "application/json");
        var respOmitted = await _client.PostAsync("/api/care-tasks", contentOmitted);
        Assert.That(respOmitted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyOmitted = await respOmitted.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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
        var reqEmpty = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = []
        };
        var respEmpty = await _client.PostAsJsonAsync("/api/care-tasks", reqEmpty);
        Assert.That(respEmpty.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyEmpty = await respEmpty.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
        Assert.That(bodyEmpty, Is.Not.Null);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskEmpty = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyEmpty!.Id);
            Assert.That(taskEmpty.Resources, Is.Empty);
        }

        // Case E: Explicit PlannedResources overrides baseline defaults
        var reqExplicit = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = expectedCare.Id,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 }]
        };
        var respExplicit = await _client.PostAsJsonAsync("/api/care-tasks", reqExplicit);
        Assert.That(respExplicit.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyExplicit = await respExplicit.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
        Assert.That(bodyExplicit, Is.Not.Null);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskExplicit = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyExplicit!.Id);
            Assert.That(taskExplicit.Resources, Has.Count.EqualTo(1));
            Assert.That(taskExplicit.Resources.First().InventoryItemId, Is.EqualTo(env.ToolItemId));
        }

        // Case F: Unlinked create with PlannedResources = null creates task with zero resources
        var reqUnlinkedNull = new CreateRoutineCareTaskRequestDto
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
        var bodyUnlinkedNull = await respUnlinkedNull.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskF = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyUnlinkedNull!.Id);
            Assert.That(taskF.Resources, Is.Empty, "Unlinked null PlannedResources must persist zero resources.");
        }

        // Case G: Unlinked create with PlannedResources = [] creates task with zero resources
        var reqUnlinkedEmpty = new CreateRoutineCareTaskRequestDto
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
        var bodyUnlinkedEmpty = await respUnlinkedEmpty.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskG = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyUnlinkedEmpty!.Id);
            Assert.That(taskG.Resources, Is.Empty, "Unlinked empty PlannedResources must persist zero resources.");
        }

        // Case H: Unlinked create with explicit resources creates task with those resources
        var reqUnlinkedExplicit = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = null,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 }]
        };
        var respUnlinkedExplicit = await _client.PostAsJsonAsync("/api/care-tasks", reqUnlinkedExplicit);
        Assert.That(respUnlinkedExplicit.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var bodyUnlinkedExplicit = await respUnlinkedExplicit.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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
        var bodyUnlinkedOmitted = await respUnlinkedOmitted.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var taskI = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == bodyUnlinkedOmitted!.Id);
            Assert.That(taskI.Resources, Is.Empty, "Unlinked omitted PlannedResources in raw JSON must persist zero resources.");
        }
    }

    #endregion

    #region W2 - Cycle Interval Policy Oracles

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

        var reqZero = new CreateRoutineCareTaskRequestDto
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

        var reqNegative = new CreateRoutineCareTaskRequestDto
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

        var req = new CreateRoutineCareTaskRequestDto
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

        var req = new CreateRoutineCareTaskRequestDto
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
        var body = await resp.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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

        var req = new CreateRoutineCareTaskRequestDto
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
        var body = await resp.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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
        await db.SaveChangesAsync();

        var req = new CreateRoutineCareTaskRequestDto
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
        var body = await resp.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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
        var reqUnlinked = new CreateRoutineCareTaskRequestDto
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
        var bodyUnlinked = await respUnlinked.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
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

            var reqOneTime = new CreateRoutineCareTaskRequestDto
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
            Assert.That(respOneTime.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            var bodyOneTime = await respOneTime.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(JsonOptions);
            Assert.That(bodyOneTime, Is.Not.Null);

            var taskOneTime = await db.CareTasks.SingleAsync(t => t.Id == bodyOneTime!.Id);
            Assert.That(taskOneTime.CycleIntervalDays, Is.Null, "OneTime care action tasks must snapshot null CycleIntervalDays.");
        }
    }

    #endregion

    #region W3 - Details, Notes, Terminal States Lock & Zero Mutations

    [Test]
    public async Task UpdateDetails_HappyPath_AndFullResourceMatrix()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2), addResources: true);

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case A: PlannedResources = null keeps existing resources
        var reqKeepResources = new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Updated instructions",
            Notes = "Updated notes",
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            PlannedResources = null,
            RowVersion = rowVersion
        };
        var respKeep = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqKeepResources);
        Assert.That(respKeep.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyKeep = await respKeep.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponseDto>(JsonOptions);
        Assert.That(bodyKeep, Is.Not.Null);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            var toolRes = dbTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            var matRes = dbTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Has.Count.EqualTo(2), "PlannedResources = null must keep existing resources.");
                Assert.That(toolRes.PlannedQuantity, Is.EqualTo(5m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(3m));
                Assert.That(matRes.PlannedQuantity, Is.EqualTo(10m));
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(10m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(3m), "Tool pool reservation must remain unchanged.");
                Assert.That(material.ReservedQuantity, Is.EqualTo(10m), "Material pool reservation must remain unchanged.");
                Assert.That(dbTask.WorkInstructions, Is.EqualTo("Updated instructions"));
                Assert.That(dbTask.Notes, Is.EqualTo("Updated notes"));
                Assert.That(dbTask.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case A2: Omitted plannedResources in JSON keeps existing resources
        var jsonOmitted = $$"""
        {
            "workInstructions": "Instructions with omitted resources",
            "notes": "Notes with omitted resources",
            "executionMethod": "Worker",
            "rowVersion": "{{rowVersion}}"
        }
        """;
        var contentOmitted = new StringContent(jsonOmitted, Encoding.UTF8, "application/json");
        var respOmitted = await _client.PutAsync($"/api/care-tasks/{task.Id}/details", contentOmitted);
        Assert.That(respOmitted.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            var toolRes = dbTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            var matRes = dbTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Has.Count.EqualTo(2), "Omitted plannedResources must keep existing resources.");
                Assert.That(toolRes.PlannedQuantity, Is.EqualTo(5m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(3m));
                Assert.That(matRes.PlannedQuantity, Is.EqualTo(10m));
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(10m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(3m), "Tool pool reservation must remain unchanged.");
                Assert.That(material.ReservedQuantity, Is.EqualTo(10m), "Material pool reservation must remain unchanged.");
                Assert.That(dbTask.WorkInstructions, Is.EqualTo("Instructions with omitted resources"));
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case Delta: Array replacement / delta (Tool quantity changed to 2, Material removed)
        var reqDelta = new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Delta replacement instructions",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 2m }],
            RowVersion = rowVersion
        };
        var respDelta = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqDelta);
        Assert.That(respDelta.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Has.Count.EqualTo(1));
                Assert.That(dbTask.Resources.First().InventoryItemId, Is.EqualTo(env.ToolItemId));
                Assert.That(dbTask.Resources.First().PlannedQuantity, Is.EqualTo(2m));
                Assert.That(dbTask.Resources.First().ReservedQuantity, Is.EqualTo(2m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(2m), "Tool reserved quantity must reflect new allocation.");
                Assert.That(material.ReservedQuantity, Is.EqualTo(0m), "Removed material must release previous reservation.");
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case B: PlannedResources = [] releases all own reservations
        var reqClearResources = new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Cleared resources",
            Notes = "Empty resources",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [],
            RowVersion = rowVersion
        };
        var respClear = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqClearResources);
        Assert.That(respClear.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var toolAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var materialAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Is.Empty, "PlannedResources = [] must release all own reservations.");
                Assert.That(toolAfter.ReservedQuantity, Is.EqualTo(0m), "Pool tool reservation must be released to 0m.");
                Assert.That(materialAfter.ReservedQuantity, Is.EqualTo(0m), "Pool material reservation must be released to 0m.");
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case C: When status is not Scheduled (e.g. InProgress) -> 409 Conflict
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            db.Entry(dbTask).Property(t => t.Status).CurrentValue = CareTaskStatus.InProgress;
            await db.SaveChangesAsync();
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var reqLocked = new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Cannot update in progress",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rowVersion
        };
        var respLocked = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqLocked);
        Assert.That(respLocked.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task UpdateNotes_WhenStatusScheduledOrInProgress_Returns200OK()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            _timeProvider.GetVietnamToday().AddDays(2),
            status: CareTaskStatus.InProgress);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var rowVersion = Convert.ToBase64String(dbTask.RowVersion);

        var request = new UpdateCareTaskNotesRequestDto
        {
            Notes = "Field observation update",
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var body = await response.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(body!.Id, Is.EqualTo(task.Id));
            Assert.That(body.Notes, Is.EqualTo("Field observation update"));
            Assert.That(Convert.FromBase64String(body.RowVersion), Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task TerminalStates_UpdateNotesAndDetails_Returns409AndPerformsZeroMutations()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var terminalStatuses = new[] { CareTaskStatus.Completed, CareTaskStatus.Verified, CareTaskStatus.Cancelled };

        foreach (var status in terminalStatuses)
        {
            var task = await SeedRoutineTaskAsync(
                env,
                CareTaskTargetScope.Zone,
                _timeProvider.GetVietnamToday().AddDays(2),
                status: status,
                addResources: true);

            string rowVersion;
            string originalNotes;
            string originalInstructions;
            int auditCountBefore;
            decimal toolReservedBefore;
            decimal materialReservedBefore;
            var resourcesBefore = new List<(Guid Id, Guid InventoryItemId, decimal PlannedQuantity, decimal ReservedQuantity)>();
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
                var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
                var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

                rowVersion = Convert.ToBase64String(dbTask.RowVersion);
                originalNotes = dbTask.Notes ?? string.Empty;
                originalInstructions = dbTask.WorkInstructions ?? string.Empty;
                auditCountBefore = await db.ChangeHistories.CountAsync(h => h.EntityId == task.Id);
                toolReservedBefore = tool.ReservedQuantity;
                materialReservedBefore = material.ReservedQuantity;
                resourcesBefore = dbTask.Resources
                    .Select(r => (r.Id, r.InventoryItemId, r.PlannedQuantity, r.ReservedQuantity))
                    .OrderBy(r => r.InventoryItemId)
                    .ToList();
            }

            // Attempt Notes update
            var reqNotes = new UpdateCareTaskNotesRequestDto
            {
                Notes = $"Attempted note on {status}",
                RowVersion = rowVersion
            };
            var respNotes = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqNotes);
            Assert.That(respNotes.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), $"Updating notes on terminal status {status} must return 409.");
            var probNotes = await respNotes.Content.ReadAsStringAsync();
            Assert.That(probNotes, Does.Contain(CareTaskErrors.InvalidStatusTransition.Code));

            // Attempt Details update
            var reqDetails = new UpdateCareTaskDetailsRequestDto
            {
                WorkInstructions = $"Attempted instructions on {status}",
                ExecutionMethod = CareTaskExecutionMethod.Personal,
                RowVersion = rowVersion
            };
            var respDetails = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqDetails);
            Assert.That(respDetails.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), $"Updating details on terminal status {status} must return 409.");

            // Verify ZERO mutations persisted
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
                var auditCountAfter = await db.ChangeHistories.CountAsync(h => h.EntityId == task.Id);
                var toolAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
                var materialAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
                var resourcesAfter = dbTask.Resources
                    .Select(r => (r.Id, r.InventoryItemId, r.PlannedQuantity, r.ReservedQuantity))
                    .OrderBy(r => r.InventoryItemId)
                    .ToList();

                Assert.Multiple(() =>
                {
                    Assert.That(dbTask.Notes ?? string.Empty, Is.EqualTo(originalNotes), $"Notes must not be mutated for {status}.");
                    Assert.That(dbTask.WorkInstructions ?? string.Empty, Is.EqualTo(originalInstructions), $"WorkInstructions must not be mutated for {status}.");
                    Assert.That(Convert.ToBase64String(dbTask.RowVersion), Is.EqualTo(rowVersion), $"RowVersion must not be mutated for {status}.");
                    Assert.That(dbTask.Status, Is.EqualTo(status), $"Status must remain {status}.");
                    Assert.That(auditCountAfter, Is.EqualTo(auditCountBefore), $"Zero change histories must be recorded for failed terminal updates on {status}.");
                    Assert.That(toolAfter.ReservedQuantity, Is.EqualTo(toolReservedBefore), $"Tool reservations must not change for {status}.");
                    Assert.That(materialAfter.ReservedQuantity, Is.EqualTo(materialReservedBefore), $"Material reservations must not change for {status}.");
                    Assert.That(resourcesAfter, Has.Count.EqualTo(resourcesBefore.Count), $"Resource count must remain {resourcesBefore.Count} for {status}.");
                    for (int i = 0; i < resourcesBefore.Count; i++)
                    {
                        Assert.That(resourcesAfter[i].Id, Is.EqualTo(resourcesBefore[i].Id), $"Resource Id must not mutate for {status}.");
                        Assert.That(resourcesAfter[i].InventoryItemId, Is.EqualTo(resourcesBefore[i].InventoryItemId), $"InventoryItemId must not mutate for {status}.");
                        Assert.That(resourcesAfter[i].PlannedQuantity, Is.EqualTo(resourcesBefore[i].PlannedQuantity), $"PlannedQuantity must not mutate for {status}.");
                        Assert.That(resourcesAfter[i].ReservedQuantity, Is.EqualTo(resourcesBefore[i].ReservedQuantity), $"ReservedQuantity must not mutate for {status}.");
                    }
                });
            }
        }
    }

    [Test]
    public async Task Reschedule_WhenPastExecutionDate_Returns400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var rowVersion = Convert.ToBase64String(dbTask.RowVersion);

        var pastDate = _timeProvider.GetVietnamToday().AddDays(-1);
        var request = new RescheduleCareTaskRequestDto
        {
            NewExecutionDate = pastDate,
            Reason = "Dời về quá khứ",
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/reschedule", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Cancel_HappyPath_ReleasesOwnReservationsAndDeactivatesInvitation()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            _timeProvider.GetVietnamToday().AddDays(2),
            addResources: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            dbTask.ActivateInvitation("invitationHash123", "protectedToken123");
            await db.SaveChangesAsync();
        }

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var request = new CancelCareTaskRequestDto
        {
            CancellationReason = "Dừng kế hoạch chăm sóc đợt này",
            RowVersion = rowVersion
        };

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/cancel", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var body = await response.Content.ReadFromJsonAsync<CancelCareTaskResponseDto>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(body!.Id, Is.EqualTo(task.Id));
            Assert.That(body.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(body.CancellationReason, Is.EqualTo("Dừng kế hoạch chăm sóc đợt này"));
            Assert.That(Convert.FromBase64String(body.RowVersion), Has.Length.EqualTo(8));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
                Assert.That(dbTask.CancellationReason, Is.EqualTo("Dừng kế hoạch chăm sóc đợt này"));
                Assert.That(dbTask.IsInvitationActive, Is.False, "Cancelling care task must deactivate worker invitation.");
                Assert.That(dbTask.Resources.All(r => r.ReservedQuantity == 0m), Is.True, "All own reservations must be released.");
            });
        }
    }

    #endregion

    #region W4 - Pool Isolation & Transaction Rollback Oracles

    [Test]
    public async Task Cancel_PoolIsolation_ExactOwnAndPoolDeltasForToolAndMaterial()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        const decimal taskAToolQuantity = 1m;
        const decimal taskAMaterialQuantity = 2m;
        const decimal taskBToolQuantity = 1m;
        const decimal taskBMaterialQuantity = 3m;

        // Seed Task A and Task B with explicit separate resource reservations
        var taskA = await SeedRoutineTaskAsync(
            env, CareTaskTargetScope.Zone, today.AddDays(2),
            toolQuantity: taskAToolQuantity, materialQuantity: taskAMaterialQuantity);
        var taskB = await SeedRoutineTaskAsync(
            env, CareTaskTargetScope.Zone, today.AddDays(3),
            toolQuantity: taskBToolQuantity, materialQuantity: taskBMaterialQuantity);

        string rowVersionA;
        decimal toolPoolBefore;
        decimal materialPoolBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTaskA = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskA.Id);
            var tool = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);

            rowVersionA = Convert.ToBase64String(dbTaskA.RowVersion);
            toolPoolBefore = tool.AvailableQuantity;
            materialPoolBefore = material.MaterialAvailableQuantity;
        }

        var cancelRequest = new CancelCareTaskRequestDto
        {
            CancellationReason = "Hủy riêng Task A",
            RowVersion = rowVersionA
        };

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{taskA.Id}/cancel", cancelRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTaskA = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == taskA.Id);
            var dbTaskB = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == taskB.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                // Task A reservations released to zero
                Assert.That(dbTaskA.Status, Is.EqualTo(CareTaskStatus.Cancelled));
                Assert.That(dbTaskA.Resources.All(r => r.ReservedQuantity == 0m), Is.True, "Task A reservations must be fully released.");

                // Task B reservations remain EXACTLY intact
                Assert.That(dbTaskB.Status, Is.EqualTo(CareTaskStatus.Scheduled));
                var taskBToolRes = dbTaskB.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
                var taskBMaterialRes = dbTaskB.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
                Assert.That(taskBToolRes.ReservedQuantity, Is.EqualTo(taskBToolQuantity), "Task B tool reservation must remain unchanged.");
                Assert.That(taskBMaterialRes.ReservedQuantity, Is.EqualTo(taskBMaterialQuantity), "Task B material reservation must remain unchanged.");

                // Pool available quantities increase by EXACTLY Task A's released quantities
                Assert.That(tool.AvailableQuantity, Is.EqualTo(toolPoolBefore + taskAToolQuantity), "Tool available quantity must increase exactly by Task A's tool quantity.");
                Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(materialPoolBefore + taskAMaterialQuantity), "Material available quantity must increase exactly by Task A's material quantity.");
            });
        }
    }

    [Test]
    public async Task CreateRoutine_TransactionRollback_AllEntitiesRolledBackOnCommitFailure()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        decimal toolAvailableBefore;
        decimal materialAvailableBefore;
        int auditCountBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tool = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
            toolAvailableBefore = tool.AvailableQuantity;
            materialAvailableBefore = material.MaterialAvailableQuantity;
            auditCountBefore = await db.ChangeHistories.CountAsync(h => h.EntityType == "CareTask");
        }

        var request = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources =
            [
                new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 },
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 2m }
            ]
        };

        // Simulate database commit transaction failure via test interceptor
        _interceptor.FailNextCommit = true;

        var response = await _client.PostAsJsonAsync("/api/care-tasks", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError), "Commit failure must produce 500 InternalServerError.");
        Assert.That(_interceptor.PrecommitFaultHitCount, Is.GreaterThanOrEqualTo(1), "Precommit fault must actually be hit.");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tasksCount = await verifyDb.CareTasks.CountAsync(t => t.CropSeasonId == env.CropSeasonId);
        var auditCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityType == "CareTask");
        var toolAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
        var materialAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);

        Assert.Multiple(() =>
        {
            Assert.That(tasksCount, Is.EqualTo(0), "Transaction must roll back: no partial task entity may be saved.");
            Assert.That(auditCount, Is.EqualTo(auditCountBefore), "Transaction must roll back: no orphan audit history may be saved.");
            Assert.That(toolAfter.AvailableQuantity, Is.EqualTo(toolAvailableBefore), "Tool available quantity must remain untouched.");
            Assert.That(materialAfter.MaterialAvailableQuantity, Is.EqualTo(materialAvailableBefore), "Material available quantity must remain untouched.");
        });
    }

    #endregion

    #region W5 - Concurrency, Token Reuse & Validation Bounds

    [Test]
    public async Task Mutations_Concurrency_SimultaneousWritesAndSequentialTokenReuse()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2));

        string originalToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            originalToken = Convert.ToBase64String(dbTask.RowVersion);
        }

        // --- Case 1: Simultaneous competing writes on same task using initial rowVersion ---
        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var req1 = new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Simultaneous update A",
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            RowVersion = originalToken
        };
        var req2 = new UpdateCareTaskNotesRequestDto
        {
            Notes = "Simultaneous update B",
            RowVersion = originalToken
        };

        var taskA = _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", req1);
        var taskB = _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", req2);

        var responses = await Task.WhenAll(taskA, taskB);
        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must have arrived at barrier.");
            Assert.That(_interceptor.Contender2Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must have arrived at barrier.");
            Assert.That(_interceptor.ArrivedTaskIds, Does.Contain(task.Id), "Barrier must record arrival of contested task context before commit.");
        });
        _interceptor.Reset();

        var okResponse = responses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.OK);
        var conflictResponse = responses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.That(okResponse, Is.Not.Null, "Exactly one concurrent contender must commit successfully with 200 OK.");
        Assert.That(conflictResponse, Is.Not.Null, "The competing concurrent contender must receive 409 Conflict.");
        var probConflict = await conflictResponse!.Content.ReadAsStringAsync();
        Assert.That(probConflict, Does.Contain(CommonErrors.ConcurrencyConflict.Code));

        // Get the committed token from the winner
        string committedToken;
        if (okResponse == responses[0])
        {
            var body = await okResponse.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponseDto>(JsonOptions);
            committedToken = body!.RowVersion;
        }
        else
        {
            var body = await okResponse.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(JsonOptions);
            committedToken = body!.RowVersion;
        }
        Assert.That(committedToken, Is.Not.EqualTo(originalToken));

        // Sequential reuse: update using committedToken must succeed and return newestToken
        var reqReuse = new UpdateCareTaskNotesRequestDto
        {
            Notes = "Reusing committed response token",
            RowVersion = committedToken
        };
        var respReuse = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqReuse);
        Assert.That(respReuse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyReuse = await respReuse.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(JsonOptions);
        Assert.That(bodyReuse, Is.Not.Null);
        var newestToken = bodyReuse!.RowVersion;
        Assert.That(newestToken, Is.Not.EqualTo(committedToken));

        // Reusing committedToken (now stale) must receive 409 Conflict
        var respReuseOld = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqReuse);
        Assert.That(respReuseOld.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        // Malformed rowVersion returns 400 BadRequest with RowVersionInvalid
        var reqMalformed = new UpdateCareTaskNotesRequestDto
        {
            Notes = "Malformed token",
            RowVersion = "invalid-token"
        };
        var respMalformed = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqMalformed);
        Assert.That(respMalformed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probMalformed = await respMalformed.Content.ReadAsStringAsync();
        Assert.That(probMalformed, Does.Contain(CareTaskValidationCodes.RowVersionInvalid));

        // --- Case 2: Simultaneous competing reservation on same inventory pool ---
        var task1 = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(3));
        var task2 = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(3));

        string task1Token;
        string task2Token;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            task1Token = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task1.Id)).RowVersion);
            task2Token = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task2.Id)).RowVersion);
        }

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var reqTask1 = new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            WorkInstructions = "Contender 1 instructions",
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 3m }],
            RowVersion = task1Token
        };
        var reqTask2 = new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            WorkInstructions = "Contender 2 instructions",
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }],
            RowVersion = task2Token
        };

        var call1 = _client.PutAsJsonAsync($"/api/care-tasks/{task1.Id}/details", reqTask1);
        var call2 = _client.PutAsJsonAsync($"/api/care-tasks/{task2.Id}/details", reqTask2);

        var inventoryContenderResponses = await Task.WhenAll(call1, call2);
        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must have arrived at barrier.");
            Assert.That(_interceptor.Contender2Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must have arrived at barrier.");
            Assert.That(_interceptor.ArrivedInventoryItemIds, Does.Contain(env.MaterialItemId), "Barrier must record arrival of contested inventory item context before commit.");
            Assert.That(_interceptor.ArrivedTaskIds, Does.Contain(task1.Id), "Barrier must record arrival of contender task 1.");
            Assert.That(_interceptor.ArrivedTaskIds, Does.Contain(task2.Id), "Barrier must record arrival of contender task 2.");
        });
        _interceptor.Reset();

        var invOk = inventoryContenderResponses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.OK);
        var invConflict = inventoryContenderResponses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.That(invOk, Is.Not.Null, () => $"One inventory contender must commit successfully. Resp1: {inventoryContenderResponses[0].StatusCode}, Resp2: {inventoryContenderResponses[1].StatusCode}");
        Assert.That(invConflict, Is.Not.Null, "The competing task modifying the same inventory item concurrently must receive 409.");
        var probInvConflict = await invConflict!.Content.ReadAsStringAsync();
        Assert.That(probInvConflict, Does.Contain(CommonErrors.ConcurrencyConflict.Code), "Conflict response must contain ConcurrencyConflict error code.");

        bool task1Won = inventoryContenderResponses[0].StatusCode == HttpStatusCode.OK;
        var winnerTask = task1Won ? task1 : task2;
        var loserTask = task1Won ? task2 : task1;
        decimal expectedWinnerQty = task1Won ? 3m : 4m;
        string loserInitialToken = task1Won ? task2Token : task1Token;
        string winnerInitialToken = task1Won ? task1Token : task2Token;

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var material = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
            Assert.That(material.ReservedQuantity, Is.EqualTo(expectedWinnerQty), "Pool reserved quantity must match the winning contender.");
            Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(7m - expectedWinnerQty), "Pool available quantity must reflect winning delta from initial 7m.");

            var winnerDb = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == winnerTask.Id);
            Assert.That(winnerDb.Resources, Has.Count.EqualTo(1), "Winner task must have its resource allocated.");
            Assert.That(winnerDb.Resources.First().PlannedQuantity, Is.EqualTo(expectedWinnerQty));
            Assert.That(winnerDb.Resources.First().ReservedQuantity, Is.EqualTo(expectedWinnerQty));
            Assert.That(Convert.ToBase64String(winnerDb.RowVersion), Is.Not.EqualTo(winnerInitialToken), "Winner RowVersion must be updated.");

            var winnerAudits = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == winnerTask.Id && h.Action == "Update");
            Assert.That(winnerAudits, Is.GreaterThanOrEqualTo(1), "Winner task must record an update change history.");

            var loserDb = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == loserTask.Id);
            Assert.That(loserDb.Resources, Is.Empty, "Losing contender must have 0 resources persisted (no partial commit).");
            Assert.That(Convert.ToBase64String(loserDb.RowVersion), Is.EqualTo(loserInitialToken), "Losing contender RowVersion must remain unmodified.");

            var loserAudits = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == loserTask.Id && h.Action == "Update");
            Assert.That(loserAudits, Is.Zero, "Zero update change histories must be recorded for losing contender.");
        }
    }

    [Test]
    public async Task Mutations_DecimalPrecisionAndScaleValidation_Returns400()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        // Case A: Create with quantity having > 4 decimal places returns 400
        var reqCreateExcessiveDecimals = new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources =
            [
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 1.12345m }
            ]
        };
        var respCreate = await _client.PostAsJsonAsync("/api/care-tasks", reqCreateExcessiveDecimals);
        Assert.That(respCreate.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probCreate = await respCreate.Content.ReadAsStringAsync();
        Assert.That(probCreate, Does.Contain(CareTaskValidationCodes.PlannedResourcesInvalidQuantity));

        // Case B: Details update with quantity having > 4 decimal places returns 400
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var reqUpdateExcessiveDecimals = new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rowVersion,
            PlannedResources =
            [
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 2.12345m }
            ]
        };
        var respUpdate = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqUpdateExcessiveDecimals);
        Assert.That(respUpdate.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probUpdate = await respUpdate.Content.ReadAsStringAsync();
        Assert.That(probUpdate, Does.Contain(CareTaskValidationCodes.PlannedResourcesInvalidQuantity));
    }

    #endregion

    [Test]
    public async Task Reschedule_PersistedCycleVerification_AndExactDtoContract()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var originalExecutionDate = today.AddDays(2);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, originalExecutionDate);

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            typeof(CareTask).GetProperty(nameof(CareTask.CycleIntervalDays))!.SetValue(dbTask, 14);
            await db.SaveChangesAsync();
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var newDate = today.AddDays(7);
        var request = new RescheduleCareTaskRequestDto
        {
            NewExecutionDate = newDate,
            Reason = "Lùi lịch nhưng giữ chu kỳ",
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/reschedule", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var rawJson = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(rawJson, Does.Not.Contain("cycleIntervalDays"), "Reschedule response DTO must not expose CycleIntervalDays per SPEC §4.");
            Assert.That(rawJson, Does.Contain("executionDate"));
            Assert.That(rawJson, Does.Contain("rowVersion"));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            Assert.That(dbTask.ExecutionDate, Is.EqualTo(newDate));
            Assert.That(dbTask.CycleIntervalDays, Is.EqualTo(14), "Persisted CycleIntervalDays must be preserved across rescheduling.");

            var audit = await db.ChangeHistories
                .Where(h => h.EntityId == task.Id && h.Action == "Update" && h.ChangedFields == "ExecutionDate")
                .OrderByDescending(h => h.ChangedAt)
                .FirstOrDefaultAsync();
            Assert.That(audit, Is.Not.Null, "ChangeHistory must be persisted for CareTask reschedule.");
            Assert.Multiple(() =>
            {
                Assert.That(audit!.ChangedBy, Is.EqualTo(ownerId), "Audit ChangedBy must be JWT actor ID.");
                Assert.That(audit.ActorType, Is.EqualTo(ActorType.User), "Audit ActorType must be User.");
                Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty, "ClientIp must be recorded in dedicated ClientIp column.");
                Assert.That(audit.OldValues, Is.Not.Null.And.Not.Empty,
                    "ChangeHistory.OldValues must record previous ExecutionDate JSON before reschedule.");
                Assert.That(audit.NewValues, Is.Not.Null.And.Not.Empty,
                    "ChangeHistory.NewValues must record updated ExecutionDate JSON after reschedule.");
                Assert.That(audit.OldValues, Does.Not.Contain(audit.ClientIp!),
                    "ClientIp must not leak into OldValues JSON snapshot.");
                Assert.That(audit.NewValues, Does.Not.Contain(audit.ClientIp!),
                    "ClientIp must not leak into NewValues JSON snapshot.");
            });

            using var oldDoc = JsonDocument.Parse(audit!.OldValues!);
            using var newDoc = JsonDocument.Parse(audit.NewValues!);
            Assert.Multiple(() =>
            {
                Assert.That(oldDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                    Is.EqualTo(originalExecutionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                Assert.That(newDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                    Is.EqualTo(newDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            });
        }
    }

    #region W6 - ChangeHistory Audit & ProblemDetails Verification

    [Test]
    public async Task Mutations_ChangeHistoryAudit_VerifiesActorIpAndJsonSerialization()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2));

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        const string complexNotes = "Audit note: \"quoted phrase\" \\ with backslash \n and a newline character";
        var request = new UpdateCareTaskNotesRequestDto
        {
            Notes = complexNotes,
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await verifyDb.ChangeHistories
            .Where(h => h.EntityId == task.Id && h.Action == "Update" && h.ChangedFields != null && h.ChangedFields.Contains("Notes"))
            .OrderByDescending(h => h.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.That(audit, Is.Not.Null, "ChangeHistory must be persisted for Update notes.");
        Assert.Multiple(() =>
        {
            Assert.That(audit!.ChangedBy, Is.EqualTo(ownerId), "Audit ChangedBy must be JWT actor ID.");
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User), "Audit ActorType must be User.");
            Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty, "ClientIp must be recorded in dedicated ClientIp column.");
            Assert.That(audit.NewValues, Does.Not.Contain(audit.ClientIp!), "ClientIp must not leak into NewValues JSON snapshot.");
            Assert.That(audit.OldValues ?? string.Empty, Does.Not.Contain(audit.ClientIp!), "ClientIp must not leak into OldValues JSON snapshot.");
        });

        // Verify JSON parse with quotes, backslashes, and newlines
        Assert.DoesNotThrow(() =>
        {
            using var doc = JsonDocument.Parse(audit!.NewValues!);
            var parsedNotes = doc.RootElement.GetProperty("Notes").GetString();
            Assert.That(parsedNotes, Is.EqualTo(complexNotes), "Escaped JSON in ChangeHistory must parse accurately.");
        });
    }

    [Test]
    public async Task Mutations_UnsupportedMediaType_Returns415ProblemDetails()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var content = new StringContent("raw-text-payload", System.Text.Encoding.UTF8, "text/plain");

        var response = await _client.PostAsync("/api/care-tasks", content);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Contain("errorCode"));
            Assert.That(body, Does.Contain("traceId"));
        });
    }

    #endregion

    #endregion

    #region Slice R3: Execution and Verification Integration Tests (IT-EXV-001..004, 009..014, 015C, 016..017)

    [Test]
    public async Task IT_EXV_001_StartScheduledCareTask_WhenValid_ShouldTransitionToInProgressAndPersistAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        var request = new StartCareTaskRequestDto(initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var result = await response.Content.ReadFromJsonAsync<CareTaskActionResponseDto>(JsonOptions);
        Assert.That(result, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Id, Is.EqualTo(task.Id));
            Assert.That(result.Status, Is.EqualTo("InProgress"));
            Assert.That(result.StartedAt, Is.Not.Null);
            Assert.That(result.CompletedAt, Is.Null);
            Assert.That(result.VerifiedAt, Is.Null);
            Assert.That(result.NextExpectedDate, Is.Null);
            Assert.That(result.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(result.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes (SQL Server rowversion timestamp)");
            Assert.That(result.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.StartedAt, Is.EqualTo(result!.StartedAt));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(result.RowVersion));
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be appended upon starting task");

        var startAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(startAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(startAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(startAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(startAudit.ChangedFields, Does.Contain("StartedAt"));
        });
    }

    [Test]
    public async Task IT_EXV_002_StartCareTask_WhenTaskAlreadyInProgressOrCompleted_ShouldReturn409Conflict()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedInProgressTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var request = new StartCareTaskRequestDto(initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskErrors.InvalidStatusTransition.Code));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_003_StartCareTask_WhenRacingRequestsWithSameRowVersion_ShouldEnforceConcurrencyConflict409()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var request = new StartCareTaskRequestDto(initialRowVersion);
        var call1 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);
        var call2 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);

        var responses = await Task.WhenAll(call1, call2);

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must arrive at barrier");
            Assert.That(_interceptor.Contender2Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must trip barrier");
        });
        _interceptor.Reset();

        var successResponses = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ToList();
        var conflictResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(successResponses, Has.Count.EqualTo(1), "Exactly one start request must succeed with 200 OK");
            Assert.That(conflictResponses, Has.Count.EqualTo(1), "Racing start request must fail with 409 Conflict");
        });

        var conflictBody = await conflictResponses[0].Content.ReadAsStringAsync();
        Assert.That(conflictBody, Does.Contain(CommonErrors.ConcurrencyConflict.Code));

        var successResult = await successResponses[0].Content.ReadFromJsonAsync<CareTaskActionResponseDto>(JsonOptions);
        Assert.That(successResult, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(successResult!.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(successResult.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(successResult.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.StartedAt, Is.EqualTo(successResult!.StartedAt));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(successResult.RowVersion));
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be persisted for the successful Start request");

        var startAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(startAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(startAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(startAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(startAudit.ChangedFields, Does.Contain("StartedAt"));
        });
    }

    [Test]
    public async Task IT_EXV_004_StartCareTask_WhenTaskIsForeignOrNotFound_ShouldMaskWith404NotFound()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var foreignEnv = await SeedForeignEnvironmentAsync();
        var today = _timeProvider.GetVietnamToday();
        var foreignTask = await SeedRoutineTaskAsync(foreignEnv, CareTaskTargetScope.Zone, today.AddDays(1));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbForeignTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);
        var foreignRowVersion = Convert.ToBase64String(dbForeignTask.RowVersion);

        // Case A: Foreign task
        var foreignRequest = new StartCareTaskRequestDto(foreignRowVersion);
        var foreignResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{foreignTask.Id}/start", foreignRequest);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var foreignBody = await foreignResponse.Content.ReadAsStringAsync();
        Assert.That(foreignBody, Does.Contain(CareTaskErrors.NotFound(foreignTask.Id).Code));

        // Case B: Non-existent task ID
        var missingTaskId = Guid.NewGuid();
        var missingRequest = new StartCareTaskRequestDto(foreignRowVersion);
        var missingResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{missingTaskId}/start", missingRequest);

        Assert.Multiple(() =>
        {
            Assert.That(missingResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var missingBody = await missingResponse.Content.ReadAsStringAsync();
        Assert.That(missingBody, Does.Contain(CareTaskErrors.NotFound(missingTaskId).Code));

        // DB state check: Foreign task remains unchanged
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedForeignTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedForeignTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(persistedForeignTask.StartedAt, Is.Null);
            Assert.That(persistedForeignTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedForeignTask.RowVersion), Is.EqualTo(foreignRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_009_RequestCareTaskRework_WhenCompletedTaskWithCurrent_ShouldMoveCurrentToHistoryAndReturnInProgress()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        var request = new RequestCareTaskReworkRequestDto("Rows 3-4 missed", initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var result = await response.Content.ReadFromJsonAsync<CareTaskActionResponseDto>(JsonOptions);
        Assert.That(result, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Id, Is.EqualTo(task.Id));
            Assert.That(result.Status, Is.EqualTo("InProgress"));
            Assert.That(result.CompletedAt, Is.Null, "SPEC ACT-03 requires action response completedAt to be null after rework");
            Assert.That(result.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(result.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(result.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.CurrentCompletion, Is.Null, "CurrentCompletion must be cleared to null upon rework request");
            Assert.That(persistedTask.CompletionHistory, Has.Count.EqualTo(1), "Previous completion must be archived into CompletionHistory");
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(result!.RowVersion));
        });

        var historyRecord = persistedTask.CompletionHistory[0];
        Assert.Multiple(() =>
        {
            Assert.That(historyRecord.ReworkReason, Is.EqualTo("Rows 3-4 missed"));
            Assert.That(historyRecord.ReworkRequestedByUserId, Is.EqualTo(ownerId));
            Assert.That(historyRecord.ReworkRequestedAt, Is.Not.Null);
            Assert.That(historyRecord.CompletionNotes, Is.EqualTo("Seeded completion notes"));
            Assert.That(historyRecord.PhotoAttachmentIds, Has.Count.EqualTo(1));
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be appended upon rework");

        var reworkAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(reworkAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(reworkAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("CurrentCompletion"));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("CompletionHistory"));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("ReworkReason"));
        });
    }

    [Test]
    public async Task IT_EXV_010_RequestCareTaskRework_WhenTaskNotCompleted_ShouldReturn409Conflict()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var request = new RequestCareTaskReworkRequestDto("Valid reason", initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", request);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskErrors.InvalidStatusTransition.Code));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_011_RequestCareTaskRework_WhenReasonOmittedOrWhitespaceOrTooLong_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        // Subcase A: Empty string
        var emptyReq = new RequestCareTaskReworkRequestDto("", initialRowVersion);
        var emptyResp = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", emptyReq);
        Assert.That(emptyResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var emptyBody = await emptyResp.Content.ReadAsStringAsync();
        Assert.That(emptyBody, Does.Contain(CareTaskValidationCodes.ReworkReasonRequired));

        // Subcase B: Whitespace-only
        var wsReq = new RequestCareTaskReworkRequestDto("   ", initialRowVersion);
        var wsResp = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", wsReq);
        Assert.That(wsResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var wsBody = await wsResp.Content.ReadAsStringAsync();
        Assert.That(wsBody, Does.Contain(CareTaskValidationCodes.ReworkReasonRequired));

        // Subcase C: Length > 500 characters
        var longReq = new RequestCareTaskReworkRequestDto(new string('X', 501), initialRowVersion);
        var longResp = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", longReq);
        Assert.That(longResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var longBody = await longResp.Content.ReadAsStringAsync();
        Assert.That(longBody, Does.Contain(CareTaskValidationCodes.ReworkReasonMaxLength));

        // DB state check: Task remains Completed
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_012_VerifyCareTask_WhenCompletedWithResources_ShouldReconcileInventoryAndSetVerified()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        // Seed additional stock for material: 20kg extra
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var mat = await setupDb.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            mat.RecordStockReceipt(20m, 50000m, _timeProvider.GetUtcNow());
            await setupDb.SaveChangesAsync();
        }

        var task = await SeedCompletedTaskAsync(
            env,
            today.AddDays(1),
            addResources: true,
            toolQuantity: 2m,
            materialQuantity: 10m,
            cycleIntervalDays: 14);

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        var verifyRequest = new VerifyCareTaskRequestDto(
            ResourceVerifications: [
                new ResourceVerificationItemDto(env.MaterialItemId, ActualQuantityUsed: 10.5m),
                new ResourceVerificationItemDto(env.ToolItemId, ReturnedQuantity: 2m, DamagedQuantity: 0m, LostQuantity: 0m)
            ],
            ActualVerifiedDate: today,
            TotalLaborCost: 150000.00m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var result = await response.Content.ReadFromJsonAsync<CareTaskActionResponseDto>(JsonOptions);
        Assert.That(result, Is.Not.Null);

        var expectedNextDate = today.AddDays(14);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Id, Is.EqualTo(task.Id));
            Assert.That(result.Status, Is.EqualTo("Verified"));
            Assert.That(result.VerifiedAt, Is.Not.Null);
            Assert.That(result.NextExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(result.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(result.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(result.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(persistedTask.VerifiedAt, Is.EqualTo(result!.VerifiedAt));
            Assert.That(persistedTask.VerifiedByUserId, Is.EqualTo(ownerId));
            Assert.That(persistedTask.TotalLaborCost, Is.EqualTo(150000.00m));
            Assert.That(persistedTask.NextExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(result.RowVersion));
        });

        var persistedMaterial = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var persistedTool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        Assert.Multiple(() =>
        {
            Assert.That(persistedMaterial.ReservedQuantity, Is.EqualTo(0m), "Material reservation must be fully cleared to 0");
            Assert.That(persistedMaterial.OnHandQuantity, Is.EqualTo(27m - 10.5m), "Material OnHand must be deducted by actual used quantity");
            Assert.That(persistedTool.ReservedQuantity, Is.EqualTo(0m), "Tool reservation must be fully cleared to 0");
            Assert.That(persistedTool.AvailableQuantity, Is.EqualTo(3m), "Tool available pool must reflect returned tools");
            Assert.That(persistedTool.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(persistedTool.LostQuantity, Is.EqualTo(0m));
        });

        // Oracle full reconciliation on TaskResources
        var taskMaterialRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
        Assert.Multiple(() =>
        {
            Assert.That(taskMaterialRes.ActualQuantityUsed, Is.EqualTo(10.5m), "Task material actual quantity used must match verification input");
            Assert.That(taskMaterialRes.ReservedQuantity, Is.EqualTo(0m), "Task material reserved quantity must be zeroed upon verification");
        });

        var taskToolRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
        Assert.Multiple(() =>
        {
            Assert.That(taskToolRes.ReturnedQuantity, Is.EqualTo(2m), "Task tool returned quantity must match verification input");
            Assert.That(taskToolRes.DamagedQuantity, Is.EqualTo(0m), "Task tool damaged quantity must match verification input");
            Assert.That(taskToolRes.LostQuantity, Is.EqualTo(0m), "Task tool lost quantity must match verification input");
            Assert.That(taskToolRes.ReservedQuantity, Is.EqualTo(0m), "Task tool reserved quantity must be zeroed upon verification");
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be appended upon verification");

        var verifyAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(verifyAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(verifyAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Resources"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("NextExpectedDate"));
        });
    }

    [Test]
    public async Task IT_EXV_013_VerifyCareTask_WhenToolBalanceMismatch_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(
            env,
            today.AddDays(1),
            addResources: true,
            toolQuantity: 3m,
            materialQuantity: 5m);

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var initialMaterial = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var initialTool = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        var initialMaterialRes = initialTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
        var initialToolRes = initialTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);

        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id);

        // Tool planned = 3m, but returned (2) + damaged (0) + lost (0) = 2 != 3
        var verifyRequest = new VerifyCareTaskRequestDto(
            ResourceVerifications: [
                new ResourceVerificationItemDto(env.MaterialItemId, ActualQuantityUsed: 5m),
                new ResourceVerificationItemDto(env.ToolItemId, ReturnedQuantity: 2m, DamagedQuantity: 0m, LostQuantity: 0m)
            ],
            ActualVerifiedDate: today,
            TotalLaborCost: 100000.00m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskErrors.ToolQuantityMismatch.Code));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);
        var persistedMaterial = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var persistedTool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        Assert.Multiple(() =>
        {
            // Task invariants: state unchanged
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed), "Task status must remain Completed upon aborted verification");
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion), "RowVersion must remain untouched");
            Assert.That(persistedTask.VerifiedAt, Is.Null, "VerifiedAt must remain null");
            Assert.That(persistedTask.VerifiedByUserId, Is.Null, "VerifiedByUserId must remain null");

            // Inventory pools: zero inventory changes per Report 5.2 row 44
            Assert.That(persistedMaterial.OnHandQuantity, Is.EqualTo(initialMaterial.OnHandQuantity), "Material OnHand must remain untouched");
            Assert.That(persistedMaterial.ReservedQuantity, Is.EqualTo(initialMaterial.ReservedQuantity), "Material ReservedQuantity must remain untouched");
            Assert.That(persistedTool.ReservedQuantity, Is.EqualTo(initialTool.ReservedQuantity), "Tool ReservedQuantity must remain untouched");
            Assert.That(persistedTool.AvailableQuantity, Is.EqualTo(initialTool.AvailableQuantity), "Tool AvailableQuantity must remain untouched");
            Assert.That(persistedTool.DamagedQuantity, Is.EqualTo(initialTool.DamagedQuantity), "Tool DamagedQuantity must remain untouched");
            Assert.That(persistedTool.LostQuantity, Is.EqualTo(initialTool.LostQuantity), "Tool LostQuantity must remain untouched");

            // TaskResources: no partial reconciliation mutations
            var persistedMaterialRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
            Assert.That(persistedMaterialRes.ActualQuantityUsed, Is.EqualTo(initialMaterialRes.ActualQuantityUsed), "Task material actual quantity must remain untouched");
            Assert.That(persistedMaterialRes.ReservedQuantity, Is.EqualTo(initialMaterialRes.ReservedQuantity), "Task material reserved quantity must remain untouched");

            var persistedToolRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            Assert.That(persistedToolRes.ReturnedQuantity, Is.EqualTo(initialToolRes.ReturnedQuantity), "Task tool returned quantity must remain untouched");
            Assert.That(persistedToolRes.DamagedQuantity, Is.EqualTo(initialToolRes.DamagedQuantity), "Task tool damaged quantity must remain untouched");
            Assert.That(persistedToolRes.LostQuantity, Is.EqualTo(initialToolRes.LostQuantity), "Task tool lost quantity must remain untouched");
            Assert.That(persistedToolRes.ReservedQuantity, Is.EqualTo(initialToolRes.ReservedQuantity), "Task tool reserved quantity must remain untouched");
        });

        var afterAuditCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == task.Id);
        Assert.That(afterAuditCount, Is.EqualTo(initialAuditCount), "Zero mutation audit records must be added for rejected verification request (transaction abort)");
    }

    [Test]
    public async Task IT_EXV_014_VerifyCareTask_WhenActualVerifiedDateInFuture_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var tomorrowInVietnam = today.AddDays(1);
        var verifyRequest = new VerifyCareTaskRequestDto(
            ResourceVerifications: null,
            ActualVerifiedDate: tomorrowInVietnam,
            TotalLaborCost: 0m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskValidationCodes.ActualVerifiedDateFutureDate));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_015_VariantC_VerifyCareTask_WhenRacingRequestsWithSameRowVersion_ShouldEnforceConcurrencyConflict409()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        // Seed additional stock for material: 20kg extra
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var mat = await setupDb.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            mat.RecordStockReceipt(20m, 50000m, _timeProvider.GetUtcNow());
            await setupDb.SaveChangesAsync();
        }

        var task = await SeedCompletedTaskAsync(
            env,
            today.AddDays(1),
            addResources: true,
            toolQuantity: 2m,
            materialQuantity: 5m,
            cycleIntervalDays: 7);

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.Include(t => t.Resources).AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var verifyRequest = new VerifyCareTaskRequestDto(
            ResourceVerifications: [
                new ResourceVerificationItemDto(env.MaterialItemId, ActualQuantityUsed: 5m),
                new ResourceVerificationItemDto(env.ToolItemId, ReturnedQuantity: 2m, DamagedQuantity: 0m, LostQuantity: 0m)
            ],
            ActualVerifiedDate: today,
            TotalLaborCost: 100000.00m,
            RowVersion: initialRowVersion);

        var call1 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);
        var call2 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        var responses = await Task.WhenAll(call1, call2);

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must arrive at barrier");
            Assert.That(_interceptor.Contender2Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must trip barrier");
        });
        _interceptor.Reset();

        var successResponses = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ToList();
        var conflictResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(successResponses, Has.Count.EqualTo(1), "Variant C: Exactly one Verify request must succeed with 200 OK");
            Assert.That(conflictResponses, Has.Count.EqualTo(1), "Variant C: Racing Verify request must fail with 409 Conflict");
        });

        var conflictBody = await conflictResponses[0].Content.ReadAsStringAsync();
        Assert.That(conflictBody, Does.Contain(CommonErrors.ConcurrencyConflict.Code));

        var successResult = await successResponses[0].Content.ReadFromJsonAsync<CareTaskActionResponseDto>(JsonOptions);
        Assert.That(successResult, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(successResult!.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(successResult.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(successResult.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);
        var persistedMaterial = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var persistedTool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(persistedTask.NextExpectedDate, Is.EqualTo(today.AddDays(7)), "NextExpectedDate calculated exactly once");
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(successResult!.RowVersion));

            // Inventory pools: deducted/cleared exactly once
            Assert.That(persistedMaterial.OnHandQuantity, Is.EqualTo(27m - 5m), "Inventory material must be deducted exactly once, preventing double posting");
            Assert.That(persistedMaterial.ReservedQuantity, Is.EqualTo(0m), "Material reservation must be cleared to 0 exactly once");
            Assert.That(persistedTool.ReservedQuantity, Is.EqualTo(0m), "Tool reservation must be cleared to 0 exactly once");
            Assert.That(persistedTool.AvailableQuantity, Is.EqualTo(3m), "Tool pool must reflect returned tools exactly once");
            Assert.That(persistedTool.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(persistedTool.LostQuantity, Is.EqualTo(0m));

            // TaskResources: reconciled exactly once
            var matRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
            Assert.That(matRes.ActualQuantityUsed, Is.EqualTo(5m), "Task material actual quantity must be reconciled exactly once");
            Assert.That(matRes.ReservedQuantity, Is.EqualTo(0m), "Task material reserved quantity must be zeroed");

            var toolRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            Assert.That(toolRes.ReturnedQuantity, Is.EqualTo(2m), "Task tool returned quantity must be reconciled exactly once");
            Assert.That(toolRes.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(toolRes.LostQuantity, Is.EqualTo(0m));
            Assert.That(toolRes.ReservedQuantity, Is.EqualTo(0m), "Task tool reserved quantity must be zeroed");
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit history record must be persisted for the successful Verify request");

        var verifyAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(verifyAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(verifyAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Resources"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("NextExpectedDate"));
        });
    }

    [Test]
    public async Task IT_EXV_016_VerifyCareTask_WhenCallerLacksOrchardOwnerRole_ShouldReturn403Forbidden()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        // Authenticate as non-owner role (CooperativeRepresentative per Domain Constants Roles)
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var verifyRequest = new VerifyCareTaskRequestDto(
            ResourceVerifications: null,
            ActualVerifiedDate: today,
            TotalLaborCost: 50000m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        var errorBody = await response.Content.ReadAsStringAsync();
        using var jsonDoc = JsonDocument.Parse(errorBody);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_017_VerifyCareTask_WhenTaskIsForeignOrNotFound_ShouldMaskWith404NotFound()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var foreignEnv = await SeedForeignEnvironmentAsync();
        var today = _timeProvider.GetVietnamToday();
        var foreignTask = await SeedCompletedTaskAsync(foreignEnv, today.AddDays(1));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbForeignTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);
        var foreignRowVersion = Convert.ToBase64String(dbForeignTask.RowVersion);

        // Case A: Foreign task verification
        var foreignRequest = new VerifyCareTaskRequestDto(
            ResourceVerifications: null,
            ActualVerifiedDate: today,
            TotalLaborCost: 0m,
            RowVersion: foreignRowVersion);

        var foreignResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{foreignTask.Id}/verify", foreignRequest);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var foreignBody = await foreignResponse.Content.ReadAsStringAsync();
        Assert.That(foreignBody, Does.Contain(CareTaskErrors.NotFound(foreignTask.Id).Code));

        // Case B: Non-existent task verification
        var missingTaskId = Guid.NewGuid();
        var missingRequest = new VerifyCareTaskRequestDto(
            ResourceVerifications: null,
            ActualVerifiedDate: today,
            TotalLaborCost: 0m,
            RowVersion: foreignRowVersion);

        var missingResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{missingTaskId}/verify", missingRequest);

        Assert.Multiple(() =>
        {
            Assert.That(missingResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var missingBody = await missingResponse.Content.ReadAsStringAsync();
        Assert.That(missingBody, Does.Contain(CareTaskErrors.NotFound(missingTaskId).Code));

        // DB state check: Foreign task remains Completed
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedForeignTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedForeignTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedForeignTask.VerifiedAt, Is.Null);
            Assert.That(persistedForeignTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedForeignTask.RowVersion), Is.EqualTo(foreignRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_OD1_VerifyCareTask_WhenExpectedCareIsRecurringOrOneTime_ShouldRolloverRecurringAndKeepOneTimeUnchanged()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var now = _timeProvider.GetUtcNow();

        Guid recurringTaskId;
        Guid oneTimeTaskId;
        Guid recurringEcId;
        Guid oneTimeEcId;
        DateOnly initialOneTimeDate;
        string recurringRowVersion;
        string oneTimeRowVersion;

        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.Zone)
                .SingleAsync(s => s.Id == env.CropSeasonId && s.ZoneId == env.ZoneId);
            var stage = await db.CropSeasonStages
                .SingleAsync(s => s.Id == env.CropSeasonStageId && s.CropSeasonId == season.Id);
            var zone = season.Zone!;
            var expectedCares = await db.ExpectedCares
                .Where(ec => ec.CropSeasonStageId == stage.Id)
                .Include(ec => ec.CareAction)
                .ToListAsync();

            var recurringEc = expectedCares.Single(ec => ec.CareAction!.Recurrence == CareActionRecurrence.Recurring);
            var oneTimeEc = expectedCares.Single(ec => ec.CareAction!.Recurrence == CareActionRecurrence.OneTime);

            recurringEcId = recurringEc.Id;
            oneTimeEcId = oneTimeEc.Id;
            initialOneTimeDate = oneTimeEc.ExpectedDate;

            var recurringTask = CareTask.CreateRoutine(
                env.OrchardId,
                env.CropSeasonId,
                env.CropSeasonStageId,
                CareTaskTargetScope.Zone,
                today.AddDays(3),
                CareTaskExecutionMethod.Personal,
                cropSeason: season,
                cropSeasonStage: stage,
                expectedCareId: recurringEc.Id,
                expectedCare: recurringEc,
                targetZoneId: zone.Id,
                targetZone: zone,
                cycleIntervalDays: recurringEc.CareAction!.CycleIntervalDays).Value;

            Assert.That(recurringTask.Start(now.AddHours(-2)).IsSuccess, Is.True);
            Assert.That(recurringTask.ReportCompletion(now.AddHours(-1), [Guid.NewGuid()], "Recurring done early").IsSuccess, Is.True);

            var oneTimeTask = CareTask.CreateRoutine(
                env.OrchardId,
                env.CropSeasonId,
                env.CropSeasonStageId,
                CareTaskTargetScope.Zone,
                today.AddDays(3),
                CareTaskExecutionMethod.Personal,
                cropSeason: season,
                cropSeasonStage: stage,
                expectedCareId: oneTimeEc.Id,
                expectedCare: oneTimeEc,
                targetZoneId: zone.Id,
                targetZone: zone,
                cycleIntervalDays: null).Value;

            Assert.That(oneTimeTask.Start(now.AddHours(-2)).IsSuccess, Is.True);
            Assert.That(oneTimeTask.ReportCompletion(now.AddHours(-1), [Guid.NewGuid()], "OneTime done").IsSuccess, Is.True);

            await db.CareTasks.AddRangeAsync(recurringTask, oneTimeTask);
            await db.SaveChangesAsync();

            recurringTaskId = recurringTask.Id;
            oneTimeTaskId = oneTimeTask.Id;
            recurringRowVersion = Convert.ToBase64String(recurringTask.RowVersion);
            oneTimeRowVersion = Convert.ToBase64String(oneTimeTask.RowVersion);
        }

        var recurringResponse = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{recurringTaskId}/verify",
            new VerifyCareTaskRequestDto(null, ActualVerifiedDate: today, TotalLaborCost: null, RowVersion: recurringRowVersion));
        var oneTimeResponse = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{oneTimeTaskId}/verify",
            new VerifyCareTaskRequestDto(null, ActualVerifiedDate: today, TotalLaborCost: null, RowVersion: oneTimeRowVersion));

        Assert.Multiple(() =>
        {
            Assert.That(recurringResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(oneTimeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });

        var recurringDto = await recurringResponse.Content.ReadFromJsonAsync<CareTaskActionResponseDto>(JsonOptions);
        var oneTimeDto = await oneTimeResponse.Content.ReadFromJsonAsync<CareTaskActionResponseDto>(JsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedRecurringEc = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == recurringEcId);
        var persistedOneTimeEc = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == oneTimeEcId);

        Assert.Multiple(() =>
        {
            Assert.That(recurringDto?.NextExpectedDate, Is.EqualTo(today.AddDays(14)));
            Assert.That(persistedRecurringEc.ExpectedDate, Is.EqualTo(today.AddDays(14)));
            Assert.That(oneTimeDto?.NextExpectedDate, Is.Null);
            Assert.That(persistedOneTimeEc.ExpectedDate, Is.EqualTo(initialOneTimeDate));
        });
    }

    #endregion


    #region Fixture Helpers

    private static void AddAdjustment(
        ApplicationDbContext db,
        SeasonalCarePlan plan,
        Guid targetCropSeasonStageId,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null)
    {
        var method = typeof(SeasonalCarePlan).GetMethod(
            "AddAdjustment",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var adjustment = (CarePlanAdjustment)method!.Invoke(
            plan, [careActionId, originalRule, adjustedRule, reason, effectiveDate, newCycleIntervalDays, null])!;
        var assignStageMethod = typeof(CarePlanAdjustment).GetMethod(
            "AssignLegacyTargetStage",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        assignStageMethod!.Invoke(adjustment, [targetCropSeasonStageId]);
        db.CarePlanAdjustments.Add(adjustment);
    }

    private sealed record TestCareTaskEnvironment(
        Guid OrchardId,
        Guid ZoneId,
        Guid RowId,
        Guid PlantId,
        Guid VarietyId,
        CropSeason Season,
        CropSeasonStage Stage,
        Guid ToolItemId,
        Guid MaterialItemId,
        Plant Plant,
        PlantingRow Row,
        Zone Zone,
        Guid CropSeasonId,
        Guid CropSeasonStageId,
        Guid ForeignToolItemId = default,
        Guid ForeignPlantId = default,
        Guid ToolProductId = default,
        Guid MaterialProductId = default);

    private async Task<TestCareTaskEnvironment> SeedEnvironmentAsync(Guid ownerId)
    {
        var seededPlant = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var foreignUsername = $"foreign_{Guid.NewGuid():N}"[..18];
        var foreignEmail = $"{foreignUsername}@hqscare.com";
        var foreignOwnerId = await TestAuthHelpers.SeedUserAsync(_factory, foreignUsername, foreignEmail, "ForeignPass123!");
        var seededForeign = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, foreignOwnerId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = _timeProvider.GetVietnamToday();
        var now = _timeProvider.GetUtcNow();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seededPlant.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var zone = row.Zone!;

        var lifecycle = VarietyLifecycle.Create(seededPlant.OrchardId, seededPlant.VarietyId, today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;

        var recurringCare = seasonalStage.AddCareAction("Tỉa cành", CareActionRecurrence.Recurring, 14, null).Value;
        var oneTimeCare = seasonalStage.AddCareAction("Bón lót đợt 1", CareActionRecurrence.OneTime, null, "Giai đoạn ra nụ").Value;

        var season = CropSeason.Create(zone.Id, seededPlant.VarietyId, lifecycleStage.Id, lifecycle.Id, seasonalStage.Id,
            $"Season {suffix}", today, baselineLifecycle: lifecycle, zone: zone).Value;

        var oneTimeDates = new Dictionary<Guid, DateOnly>
        {
            [oneTimeCare.Id] = today.AddDays(7)
        };
        var planResult = season.ApplyCarePlan(lifecycle, today, oneTimeDates);
        Assert.That(planResult.IsSuccess, Is.True, $"ApplyCarePlan must succeed: {planResult.Error?.Code} - {planResult.Error?.Description}");

        var stage = season.Stages.First(s => s.SeasonalStageId == seasonalStage.Id);
        Assert.That(stage.Status, Is.EqualTo(CropSeasonStageStatus.Active), "Initial seasonal stage must be Active.");
        Assert.That(stage.ExpectedCares.Count, Is.GreaterThanOrEqualTo(2), "Initial stage must contain baseline expected cares.");

        var pieceUnit = Unit.Create($"PC_{suffix}", "Piece", "Countable item");
        var kgUnit = Unit.Create($"KG_{suffix}", "Kilogram", "Weight in kg");

        var toolProduct = InputProduct.Create($"Kéo tỉa {suffix}", "Tool", "Cái");
        var materialProduct = InputProduct.Create($"Phân bón {suffix}", "Fertilizer", "Bao");

        var tool = InventoryItem.CreateReusableTool(seededPlant.OrchardId, $"Kéo tỉa {suffix}", pieceUnit.Id, inputProductId: toolProduct.Id).Value;
        tool.RecordToolPurchase(3, 150000m, now);

        var material = InventoryItem.CreateConsumableMaterial(seededPlant.OrchardId, $"Phân bón {suffix}", kgUnit.Id, inputProductId: materialProduct.Id).Value;
        material.RecordStockReceipt(7m, 50000m, now);

        var foreignTool = InventoryItem.CreateReusableTool(seededForeign.OrchardId, $"Kéo vườn khác {suffix}", pieceUnit.Id).Value;
        foreignTool.RecordToolPurchase(3, 150000m, now);

        await db.InputProducts.AddRangeAsync(toolProduct, materialProduct);
        db.VarietyLifecycles.Add(lifecycle);
        db.CropSeasons.Add(season);
        await db.Units.AddRangeAsync(pieceUnit, kgUnit);
        await db.InventoryItems.AddRangeAsync(tool, material, foreignTool);
        await db.SaveChangesAsync();

        return new TestCareTaskEnvironment(
            seededPlant.OrchardId,
            zone.Id,
            row.Id,
            plant.Id,
            seededPlant.VarietyId,
            season,
            stage,
            tool.Id,
            material.Id,
            plant,
            row,
            zone,
            season.Id,
            stage.Id,
            foreignTool.Id,
            seededForeign.PlantId,
            toolProduct.Id,
            materialProduct.Id);
    }

    private async Task<Plant> SeedSecondPlantInSameZoneAsync(TestCareTaskEnvironment env)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = _timeProvider.GetVietnamToday();

        var position = PlantPosition.Create(env.RowId, 2, GeometryFactory.CreatePoint(new Coordinate(106.18, 10.18)));
        var plant = Plant.Create(position.Id, env.VarietyId, today.AddDays(-30), today).Value;

        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        await db.SaveChangesAsync();

        var reloadedPlant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == plant.Id);

        return reloadedPlant;
    }

    private async Task<CareTask> SeedRoutineTaskAsync(
        TestCareTaskEnvironment env,
        CareTaskTargetScope scope,
        DateOnly executionDate,
        CareTaskStatus status = CareTaskStatus.Scheduled,
        IReadOnlyCollection<Plant>? specificPlants = null,
        bool addResources = false,
        decimal? toolQuantity = null,
        decimal? materialQuantity = null)
    {
        using var scopeServices = _factory.Services.CreateScope();
        var db = scopeServices.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var result = scope switch
        {
            CareTaskTargetScope.Plant => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage, targetPlantId: env.PlantId, targetPlant: env.Plant),
            CareTaskTargetScope.SpecificPlants => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage, targetZoneId: env.ZoneId, targetZone: env.Zone,
                specificPlants: specificPlants ?? [env.Plant]),
            CareTaskTargetScope.Row => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage,
                targetRowId: env.RowId, targetRow: env.Row, targetRowZone: env.Zone),
            CareTaskTargetScope.Zone => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage, targetZoneId: env.ZoneId, targetZone: env.Zone),
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
        };

        Assert.That(result.IsSuccess, Is.True,
            () => $"CareTask factory must succeed: {result.Error.Code} - {result.Error.Description}");

        var task = result.Value;

        if (addResources || toolQuantity.HasValue || materialQuantity.HasValue)
        {
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            var now = _timeProvider.GetUtcNow();
            task.AddPlannedResource(tool, toolQuantity ?? 5m, now);
            task.AddPlannedResource(material, materialQuantity ?? 10m, now);
        }

        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        if (status != CareTaskStatus.Scheduled)
        {
            db.Entry(task).Property(t => t.Status).CurrentValue = status;
            await db.SaveChangesAsync();
        }

        return task;
    }

    private async Task<TestCareTaskEnvironment> SeedForeignEnvironmentAsync()
    {
        var foreignUsername = $"for_owner_{Guid.NewGuid():N}"[..18];
        var foreignEmail = $"{foreignUsername}@hqscare.com";
        var foreignOwnerId = await TestAuthHelpers.SeedUserAsync(_factory, foreignUsername, foreignEmail, "ForeignPass123!");
        return await SeedEnvironmentAsync(foreignOwnerId);
    }

    private async Task<CareTask> SeedInProgressTaskAsync(
        TestCareTaskEnvironment env,
        DateOnly executionDate,
        bool addResources = false,
        decimal? toolQuantity = null,
        decimal? materialQuantity = null)
    {
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            executionDate,
            addResources: addResources,
            toolQuantity: toolQuantity,
            materialQuantity: materialQuantity);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);

        var now = _timeProvider.GetUtcNow();
        var startResult = dbTask.Start(now.AddHours(-1));
        Assert.That(startResult.IsSuccess, Is.True, $"Start must succeed: {startResult.Error.Code}");

        await db.SaveChangesAsync();
        return dbTask;
    }

    private async Task<CareTask> SeedCompletedTaskAsync(
        TestCareTaskEnvironment env,
        DateOnly executionDate,
        bool addResources = false,
        decimal? toolQuantity = null,
        decimal? materialQuantity = null,
        int? cycleIntervalDays = null)
    {
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            executionDate,
            addResources: addResources,
            toolQuantity: toolQuantity,
            materialQuantity: materialQuantity);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);

        if (cycleIntervalDays.HasValue)
        {
            typeof(CareTask).GetProperty(nameof(CareTask.CycleIntervalDays))!.SetValue(dbTask, cycleIntervalDays.Value);
        }

        var now = _timeProvider.GetUtcNow();
        var startResult = dbTask.Start(now.AddHours(-2));
        Assert.That(startResult.IsSuccess, Is.True, $"Start must succeed: {startResult.Error.Code}");

        var completeResult = dbTask.ReportCompletion(now.AddHours(-1), [Guid.NewGuid()], "Seeded completion notes");
        Assert.That(completeResult.IsSuccess, Is.True, $"ReportCompletion must succeed: {completeResult.Error.Code}");

        await db.SaveChangesAsync();
        return dbTask;
    }

    #endregion

    #region Test-Local Interceptor

    private sealed class CareTaskTestInterceptor : DbCommandInterceptor, ISaveChangesInterceptor, IDbTransactionInterceptor
    {
        private readonly object _sync = new();
        public List<string> ReadCommands { get; } = new();
        public List<string> WriteCommands { get; } = new();
        public int SaveChangesCalls { get; private set; }
        public bool FailNextCommit { get; set; }
        public int PrecommitFaultHitCount { get; private set; }

        public bool EnableConcurrencyBarrier { get; set; }
        public TaskCompletionSource<bool>? Contender1Arrived { get; set; }
        public TaskCompletionSource<bool>? Contender2Arrived { get; set; }
        public List<Guid> ArrivedTaskIds { get; } = new();
        public List<Guid> ArrivedInventoryItemIds { get; } = new();
        private int _savingChangesCount;

        public void Reset()
        {
            lock (_sync)
            {
                ReadCommands.Clear();
                WriteCommands.Clear();
                SaveChangesCalls = 0;
                FailNextCommit = false;
                PrecommitFaultHitCount = 0;
                EnableConcurrencyBarrier = false;
                Contender1Arrived = null;
                Contender2Arrived = null;
                ArrivedTaskIds.Clear();
                ArrivedInventoryItemIds.Clear();
                _savingChangesCount = 0;
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                var text = command.CommandText;
                if (IsWriteCommand(text))
                {
                    WriteCommands.Add(text);
                }
                else
                {
                    ReadCommands.Add(text);
                }
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                WriteCommands.Add(command.CommandText);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            TaskCompletionSource<bool>? signal1 = null;
            TaskCompletionSource<bool>? wait2 = null;

            if (eventData.Context is not null)
            {
                var tasks = eventData.Context.ChangeTracker.Entries<CareTask>().Select(e => e.Entity.Id).ToList();
                var items = eventData.Context.ChangeTracker.Entries<InventoryItem>().Select(e => e.Entity.Id).ToList();
                lock (_sync)
                {
                    ArrivedTaskIds.AddRange(tasks);
                    ArrivedInventoryItemIds.AddRange(items);
                }
            }

            lock (_sync)
            {
                SaveChangesCalls++;
                if (EnableConcurrencyBarrier)
                {
                    _savingChangesCount++;
                    if (_savingChangesCount == 1)
                    {
                        signal1 = Contender1Arrived;
                        wait2 = Contender2Arrived;
                    }
                    else if (_savingChangesCount >= 2)
                    {
                        Contender2Arrived?.TrySetResult(true);
                    }
                }
            }

            if (signal1 is not null && wait2 is not null)
            {
                signal1.TrySetResult(true);
                // Fail-closed barrier: do not swallow TimeoutException or OperationCanceledException.
                // If contender 2 fails to arrive within 5s, throw and fail the test.
                await wait2.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            return result;
        }

        public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            lock (_sync)
            {
                SaveChangesCalls++;
            }

            return result;
        }

        public ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            return new ValueTask<int>(result);
        }

        public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
        {
            return result;
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                if (FailNextCommit)
                {
                    FailNextCommit = false;
                    PrecommitFaultHitCount++;
                    throw new InvalidOperationException("Simulated database transaction commit failure");
                }
            }

            return new ValueTask<InterceptionResult>(result);
        }

        public InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result)
        {
            lock (_sync)
            {
                if (FailNextCommit)
                {
                    FailNextCommit = false;
                    PrecommitFaultHitCount++;
                    throw new InvalidOperationException("Simulated database transaction commit failure");
                }
            }

            return result;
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

    #endregion
}
