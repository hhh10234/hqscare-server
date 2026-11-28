using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class CropSeasonsControllerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly int[] ExpectedBaselineStageOrders = [1, 2];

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
    public async Task OneTimeTearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Endpoints_WhenUnauthenticated_Return401()
    {
        var postResp = await _client.PostAsJsonAsync("/api/crop-seasons", new { });
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{Guid.NewGuid()}/care-plan", new { });
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var getByIdResp = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}");
        Assert.That(getByIdResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var getPagedResp = await _client.GetAsync("/api/crop-seasons");
        Assert.That(getPagedResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Endpoints_WhenForbiddenRole_Return403()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var postResp = await _client.PostAsJsonAsync("/api/crop-seasons", new { });
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{Guid.NewGuid()}/care-plan", new { });
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var getByIdResp = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}");
        Assert.That(getByIdResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var getPagedResp = await _client.GetAsync("/api/crop-seasons");
        Assert.That(getPagedResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Create_ValidPayload_Returns201AndLocationAndCommittedRowVersion()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var command = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Mùa 2026-2027",
            EndDate: new DateOnly(2027, 5, 15));

        var response = await _client.PostAsJsonAsync("/api/crop-seasons", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var created = await response.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions);
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.SeasonName, Is.EqualTo("Vụ Mùa 2026-2027"));
        Assert.That(created.Status, Is.EqualTo("Active"));
        Assert.That(created.StartDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
        Assert.That(created.EndDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
        Assert.That(created.InitialSeasonalStageId, Is.EqualTo(env.SeasonalStageId));
        Assert.That(created.BaselineLifecycleId, Is.EqualTo(env.LifecycleId));
        Assert.That(created.RowVersion, Is.Not.Null.And.Not.Empty);

        var rowVersionBytes = Convert.FromBase64String(created.RowVersion);
        Assert.That(rowVersionBytes, Has.Length.EqualTo(8));

        var location = response.Headers.Location?.ToString();
        Assert.That(location, Is.EqualTo($"/api/crop-seasons/{created.Id}"));

        // Verify database persistence and atomicity with ChangeHistory
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var persistedSeason = await db.CropSeasons.AsNoTracking().FirstOrDefaultAsync(s => s.Id == created.Id);
        Assert.That(persistedSeason, Is.Not.Null);
        Assert.That(created.RowVersion, Is.EqualTo(Convert.ToBase64String(persistedSeason!.RowVersion)));

        var history = await db.ChangeHistories.FirstOrDefaultAsync(h => h.EntityId == created.Id && h.Action == "Create");
        Assert.That(history, Is.Not.Null);
        Assert.That(history!.EntityType, Is.EqualTo("CropSeason"));
        Assert.That(history.ChangedBy, Is.EqualTo(userId));
    }

    [Test]
    public async Task Create_DuplicateActiveSeasonOnSameZoneAndVariety_Returns409Conflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var command = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Mùa Cam Sành 1",
            EndDate: null);

        var response1 = await _client.PostAsJsonAsync("/api/crop-seasons", command);
        Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var response2 = await _client.PostAsJsonAsync("/api/crop-seasons", command with { SeasonName = "Vụ Mùa Cam Sành 2" });
        Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var problem = await response2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.ActiveSeasonAlreadyExists"));
    }

    [Test]
    public async Task Create_ConcurrentRequestsOnSameZoneAndVariety_BarrierEnforcesSingleWinnerAndOneConflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(userId);

        var cmd1 = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Tranh Chấp 1",
            EndDate: null);

        var cmd2 = cmd1 with { SeasonName = "Vụ Tranh Chấp 2" };

        var capturedSeasonIds = new ConcurrentBag<Guid>();
        using var barrier = new Barrier(2);
        using var barrierFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IUnitOfWork>();
                services.AddScoped<IUnitOfWork>(sp =>
                {
                    var context = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new UnitOfWork(context);
                    return new ConcurrencyBarrierUnitOfWork(inner, context, barrier, TimeSpan.FromSeconds(10), capturedSeasonIds);
                });
            });
        });

        using var client1 = barrierFactory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var client2 = barrierFactory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var task1 = client1.PostAsJsonAsync("/api/crop-seasons", cmd1);
        var task2 = client2.PostAsJsonAsync("/api/crop-seasons", cmd2);

        var responses = await Task.WhenAll(task1, task2);
        var successCount = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Multiple(() =>
        {
            Assert.That(successCount, Is.EqualTo(1), "Exactly one concurrent create request must succeed.");
            Assert.That(conflictCount, Is.EqualTo(1), "Exactly one concurrent create request must fail with 409 Conflict.");
        });

        var conflictResp = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        var conflictProblem = await conflictResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(conflictProblem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.ActiveSeasonAlreadyExists"));

        var successResp = responses.Single(r => r.StatusCode == HttpStatusCode.Created);
        var successDto = (await successResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;
        var winnerId = successDto.Id;

        Assert.That(capturedSeasonIds.Count, Is.EqualTo(2), "Both concurrent requests must have reached SaveChangesAsync.");
        Assert.That(capturedSeasonIds.Contains(winnerId), Is.True);
        var loserId = capturedSeasonIds.Single(id => id != winnerId);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var existingSeasonIds = await verifyDb.CropSeasons
            .Where(s => capturedSeasonIds.Contains(s.Id))
            .Select(s => s.Id)
            .ToListAsync();
        Assert.That(existingSeasonIds, Is.EquivalentTo([winnerId]), "Only the winner season must exist in the database; loser must be rolled back.");

        var activeCount = await verifyDb.CropSeasons.CountAsync(s => s.ZoneId == env.ZoneId && s.VarietyId == env.VarietyId && s.Status == CropSeasonStatus.Active);
        Assert.That(activeCount, Is.EqualTo(1), "Exactly one active crop season must exist in the database for (ZoneId, VarietyId).");

        var caseAudits = await verifyDb.ChangeHistories
            .Where(h => capturedSeasonIds.Contains(h.EntityId))
            .ToListAsync();
        Assert.That(caseAudits, Has.Count.EqualTo(1), "Exactly one create audit record must exist for the case; loser must leave no history.");
        Assert.That(caseAudits[0].EntityId, Is.EqualTo(winnerId));
        Assert.That(caseAudits[0].Action, Is.EqualTo("Create"));
    }

    [Test]
    public async Task Create_DeterministicPersistenceFault_Returns500ProblemDetailsAndRollsBackAllMutations()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(userId);

        var faultInterceptor = new PrecommitFaultInterceptor(ctx =>
            ctx?.ChangeTracker.Entries<CropSeason>().Any(s => s.Entity.SeasonName == "Vụ Lỗi Persistence Create") == true);

        using var faultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(faultInterceptor);
            });
        });

        using var faultClient = faultFactory.CreateClient();
        faultClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var cmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Lỗi Persistence Create",
            EndDate: null);

        var response = await faultClient.PostAsJsonAsync("/api/crop-seasons", cmd);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("status").GetInt32(), Is.EqualTo(500));
        Assert.That(problem.TryGetProperty("traceId", out _), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(faultInterceptor.HookReached, Is.True, "Precommit hook must have been reached before commit.");
            Assert.That(faultInterceptor.ExecutedWritesCount, Is.GreaterThan(0), "SQL writes must have been executed against the database before faulting.");
            Assert.That(faultInterceptor.CapturedSeasonId, Is.Not.EqualTo(Guid.Empty), "Target crop season ID must have been captured.");
            Assert.That(faultInterceptor.FaultedTransaction, Is.Not.Null, "Target transaction must have been captured before commit.");
        });

        var faultedSeasonId = faultInterceptor.CapturedSeasonId;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seasonExists = await verifyDb.CropSeasons.AnyAsync(s => s.Id == faultedSeasonId || (s.ZoneId == env.ZoneId && s.VarietyId == env.VarietyId));
        Assert.That(seasonExists, Is.False, "Crop season must not be committed on persistence fault.");

        var auditsCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == faultedSeasonId);
        Assert.That(auditsCount, Is.EqualTo(0), "All audit records for the faulted season must be 100% rolled back on persistence fault.");
    }

    [Test]
    public async Task Create_Intercropping_TwoActiveSeasonsOnSameZoneWithDistinctVarieties_BothSucceed()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);
        var v2 = await SeedSecondVarietyInZoneAsync(env.OrchardId, env.ZoneId);

        // 1. Create active season for Variety 1 in Zone
        var cmd1 = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Cam Sành Xen Canh",
            EndDate: null);

        var resp1 = await _client.PostAsJsonAsync("/api/crop-seasons", cmd1);
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // 2. Create active season for Variety 2 in the SAME Zone (xen canh)
        var cmd2 = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: v2.VarietyId,
            CurrentLifecycleStageId: v2.StageId,
            BaselineLifecycleId: v2.LifecycleId,
            InitialSeasonalStageId: v2.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Bưởi Da Xanh Xen Canh",
            EndDate: null);

        var resp2 = await _client.PostAsJsonAsync("/api/crop-seasons", cmd2);
        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.Created), "Intercropping on same zone with distinct varieties must be permitted.");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var activeCount = await verifyDb.CropSeasons.CountAsync(s => s.ZoneId == env.ZoneId && s.Status == CropSeasonStatus.Active);
        Assert.That(activeCount, Is.EqualTo(2), "Both active seasons for different varieties must coexist in the same zone.");
    }

    [Test]
    public async Task Create_OwnedCrossOrchardMismatch_Returns400CrossOrchardExpense()
    {
        // SQL Server schema constraint IX_MemberOrchards_OwnerId strictly enforces a single orchard per owner (filtered unique index).
        // Therefore, multiple orchards owned by the same user cannot coexist in SQL Server integration tests.
        // This handler branch (zone/baseline belonging to another orchard of the same owner) is verified with repository doubles
        // in CreateCropSeasonCommandHandlerTests.Handle_ZoneBelongsToDifferentOrchardOfSameOwner_Returns400CrossOrchardExpense
        // and CreateCropSeasonCommandHandlerTests.Handle_BaselineLifecycleBelongsToDifferentOrchardOfSameOwner_Returns400CrossOrchardExpense.
        Assert.Ignore("Database schema enforces unique IX_MemberOrchards_OwnerId per owner; multiple owned orchards cannot coexist in SQL Server integration tests. Branch verified in CreateCropSeasonCommandHandlerTests.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task Create_NoActivePlantsInZone_Returns400BadRequest()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId, plantEnded: true);

        var command = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Mùa Không Cây",
            EndDate: null);

        var response = await _client.PostAsJsonAsync("/api/crop-seasons", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.NoActivePlantsInZone"));
    }

    [Test]
    public async Task Create_UnownedResource_Returns404NotFoundMasking()
    {
        var (token1, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token2, _, _, _, user2) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var env1 = await SeedEnvironmentAsync(user1);
        var env2 = await SeedEnvironmentAsync(user2);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        // User 1 attempts to create crop season on User 2's Zone
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: env1.OrchardId,
            ZoneId: env2.ZoneId,
            VarietyId: env1.VarietyId,
            CurrentLifecycleStageId: env1.StageId,
            BaselineLifecycleId: env1.LifecycleId,
            InitialSeasonalStageId: env1.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Tấn công tài nguyên khác",
            EndDate: null);

        var response = await _client.PostAsJsonAsync("/api/crop-seasons", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Create_EndDateBeforeStartDate_Returns400InvalidDates()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var command = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Ngày sai",
            EndDate: new DateOnly(2026, 10, 15));

        var response = await _client.PostAsJsonAsync("/api/crop-seasons", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.InvalidDates"));
    }

    [Test]
    public async Task Create_PinnedBaselineVersionStability_WhenNewerLifecycleVersionExists()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        // 1. Create season pinning version 1
        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Ghim Version Cũ",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // 2. Later, a newer Lifecycle Version 2 is created for the same variety via version transition
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var v1 = await db.VarietyLifecycles.FindAsync(env.LifecycleId);
            var lifecycleV2 = v1!.CreateNextVersion(new DateOnly(2026, 6, 1)).Value;
            var stageV2 = lifecycleV2.AddLifecycleStage(1, "Kiến thiết V2", "Giai đoạn mới").Value;
            stageV2.AddSeasonalStage(1, "Mùa V2");
            db.VarietyLifecycles.Add(lifecycleV2);
            await db.SaveChangesAsync();
        }

        // 3. Apply care plan on the season created with version 1
        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var applied = (await applyResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(JsonOptions))!;
        Assert.That(applied.LifecycleVersion, Is.EqualTo(1), "Season must remain pinned to BaselineLifecycle version 1 even when version 2 exists.");
    }

    [Test]
    public async Task ApplyCarePlan_ValidPayload_Returns200AndActivatesStageAndUpdatesRowVersion()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        // 1. Create season
        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Áp Kế Hoạch Chuẩn",
            EndDate: new DateOnly(2027, 5, 15));

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // 2. Apply care plan with OneTime date
        var oneTimeExecutionDate = new DateOnly(2026, 11, 20);
        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = oneTimeExecutionDate
            },
            ExpectedReviewDates = null
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var applied = await applyResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(JsonOptions);
        Assert.That(applied, Is.Not.Null);
        Assert.That(applied!.CropSeasonId, Is.EqualTo(created.Id));
        Assert.That(applied.PlanId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(applied.ActiveStage.StageId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(applied.LifecycleVersion, Is.EqualTo(1));
        Assert.That(applied.ActiveStage.ExpectedCares, Has.Count.EqualTo(2));
        Assert.That(applied.RowVersion, Is.Not.EqualTo(created.RowVersion), "RowVersion must update after applying care plan.");

        // Assert expected care dates in active stage
        var appliedRecurringCare = applied.ActiveStage.ExpectedCares.First(ec => ec.CareActionId == env.RecurringActionId);
        Assert.That(appliedRecurringCare.ExpectedDate, Is.EqualTo(createCmd.StartDate), "Recurring care action must have ExpectedDate equal to season StartDate.");

        var appliedOneTimeCare = applied.ActiveStage.ExpectedCares.First(ec => ec.CareActionId == env.OneTimeActionId);
        Assert.That(appliedOneTimeCare.ExpectedDate, Is.EqualTo(oneTimeExecutionDate), "One-time care action must have ExpectedDate equal to user provided execution date.");

        // 3. Verify database state with fresh context
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var persistedSeason = await db.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
            .AsNoTracking()
            .SingleAsync(s => s.Id == created.Id);

        Assert.That(persistedSeason.CarePlan, Is.Not.Null);
        Assert.That(persistedSeason.Stages, Has.Count.EqualTo(2), "Both active and upcoming seasonal stages must be created for the season.");

        var activeStage = persistedSeason.Stages.Single(st => st.Status == CropSeasonStageStatus.Active);
        Assert.That(activeStage.Id, Is.EqualTo(applied.ActiveStage.StageId));
        Assert.That(activeStage.StageOrder, Is.EqualTo(1));
        Assert.That(activeStage.ExpectedReviewDate, Is.EqualTo(createCmd.EndDate), "Default review date calculation must default to season EndDate when review date map is omitted.");
        Assert.That(activeStage.ExpectedCares, Has.Count.EqualTo(2));

        var recurringEc = activeStage.ExpectedCares.First(ec => ec.CareActionId == env.RecurringActionId);
        Assert.That(recurringEc.ExpectedDate, Is.EqualTo(createCmd.StartDate), "Persisted recurring care ExpectedDate must equal season StartDate.");

        var oneTimeEc = activeStage.ExpectedCares.First(ec => ec.CareActionId == env.OneTimeActionId);
        Assert.That(oneTimeEc.ExpectedDate, Is.EqualTo(oneTimeExecutionDate), "Persisted one-time care ExpectedDate must equal user provided execution date.");

        var upcomingStage = persistedSeason.Stages.Single(st => st.Status == CropSeasonStageStatus.NotStarted);
        Assert.That(upcomingStage.StageOrder, Is.EqualTo(2));
        Assert.That(upcomingStage.ExpectedReviewDate, Is.EqualTo(createCmd.EndDate), "Upcoming stage review date calculation must also default to season EndDate.");
        Assert.That(upcomingStage.ExpectedCares, Is.Empty, "Upcoming stages must have empty ExpectedCares upon initial plan application.");

        Assert.That(Convert.ToBase64String(persistedSeason.RowVersion), Is.EqualTo(applied.RowVersion), "Persisted RowVersion must match committed response token.");

        var updateHistory = await db.ChangeHistories.FirstOrDefaultAsync(h => h.EntityId == created.Id && h.Action == "Update");
        Assert.That(updateHistory, Is.Not.Null);
        Assert.That(updateHistory!.ChangedFields, Does.Contain("CarePlanId"));
    }

    [Test]
    public async Task ApplyCarePlan_ConcurrentRequestsWithSameRowVersion_BarrierEnforcesSingleWinnerAndOneConflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Áp Kế Hoạch Tranh Chấp",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        using var barrier = new Barrier(2);
        var diagnosticInterceptor = new DiagnosticDmlInterceptor();
        using var barrierFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(diagnosticInterceptor);
                services.RemoveAll<IUnitOfWork>();
                services.AddScoped<IUnitOfWork>(sp =>
                {
                    var context = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new UnitOfWork(context);
                    return new ConcurrencyBarrierUnitOfWork(inner, context, barrier, TimeSpan.FromSeconds(10), diagnosticInterceptor: diagnosticInterceptor);
                });
            });
        });

        using var client1 = barrierFactory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var client2 = barrierFactory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var task1 = client1.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        var task2 = client2.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);

        var responses = await Task.WhenAll(task1, task2);
        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        var diagMessages = new List<string>();
        while (diagnosticInterceptor.Messages.TryDequeue(out var msg))
        {
            diagMessages.Add(msg);
            await TestContext.Out.WriteLineAsync(msg);
            Console.WriteLine(msg);
        }

        var safeDiagSummary = diagMessages.Count > 0 ? string.Join(" | ", diagMessages) : "NO_DIAG_MESSAGES_CAPTURED";
        await TestContext.Out.WriteLineAsync($"[DIAG_SUMMARY] {safeDiagSummary}");
        Console.WriteLine($"[DIAG_SUMMARY] {safeDiagSummary}");

        var nonOkResp = responses.FirstOrDefault(r => r.StatusCode != HttpStatusCode.OK);
        string nonOkErrorCode = "NONE";
        if (nonOkResp != null)
        {
            try
            {
                var problem = await nonOkResp.Content.ReadFromJsonAsync<JsonElement>();
                if (problem.TryGetProperty("errorCode", out var ec))
                {
                    nonOkErrorCode = ec.GetString() ?? "NULL";
                }
            }
            catch
            {
                nonOkErrorCode = "NON_JSON_RESPONSE";
            }
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var plans = await verifyDb.SeasonalCarePlans.Where(p => p.CropSeasonId == created.Id).ToListAsync();
        var updateAuditsCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == created.Id && h.Action == "Update");
        var stages = await verifyDb.CropSeasonStages.Include(s => s.ExpectedCares).Where(s => s.CropSeasonId == created.Id).ToListAsync();
        var persistedSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        var okResp = responses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.OK);
        ApplySeasonalCarePlanResponseDto? okDto = null;
        if (okResp != null)
        {
            okDto = await okResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(JsonOptions);
        }

        Assert.Multiple(() =>
        {
            Assert.That(okCount, Is.EqualTo(1), "Exactly one concurrent apply request must succeed.");
            Assert.That(conflictCount, Is.EqualTo(1), $"Exactly one concurrent apply request must fail with 409 Conflict. Actual: [{responses[0].StatusCode}, {responses[1].StatusCode}] NonOkCode={nonOkErrorCode} Diag={safeDiagSummary}");

            Assert.That(nonOkErrorCode, Is.EqualTo("Common.ConcurrencyConflict"), $"[SAFE_DIAG_OUTPUT] {safeDiagSummary}");

            Assert.That(plans.Count, Is.EqualTo(1), "Exactly one seasonal care plan must exist in database.");
            if (plans.Count > 0)
            {
                Assert.That(plans[0].AppliedLifecycleVersion, Is.EqualTo(1), "Plan applied lifecycle version must match baseline lifecycle version (1).");
            }
            Assert.That(updateAuditsCount, Is.EqualTo(1), "Exactly one audit record for plan application must exist; loser must leave no history.");
            Assert.That(stages.Count, Is.EqualTo(2), "Exactly two stages from baseline must be copied and persisted.");
            Assert.That(stages.Select(s => s.StageOrder).OrderBy(o => o), Is.EqualTo(ExpectedBaselineStageOrders), "Stage orders must be exactly 1 and 2 from baseline.");

            var activeStage = stages.SingleOrDefault(s => s.Status == CropSeasonStageStatus.Active);
            Assert.That(activeStage, Is.Not.Null, "Exactly one stage must be active.");
            if (activeStage is not null)
            {
                Assert.That(activeStage.SeasonalStageId, Is.EqualTo(env.SeasonalStageId), "Active stage must correspond to initialSeasonalStageId.");
                Assert.That(activeStage.StageOrder, Is.EqualTo(1), "Active stage order must be 1.");

                var expectedCares = activeStage.ExpectedCares.ToList();
                Assert.That(expectedCares.Count, Is.EqualTo(2), "Active stage must have exactly 2 expected cares (1 recurring, 1 onetime).");

                var recCare = expectedCares.SingleOrDefault(c => c.CareActionId == env.RecurringActionId);
                Assert.That(recCare, Is.Not.Null, "Recurring care must exist.");
                if (recCare is not null)
                {
                    Assert.That(recCare.ExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 15)), "Recurring expected date must be season StartDate.");
                }

                var otCare = expectedCares.SingleOrDefault(c => c.CareActionId == env.OneTimeActionId);
                Assert.That(otCare, Is.Not.Null, "OneTime care must exist.");
                if (otCare is not null)
                {
                    Assert.That(otCare.ExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 20)), "OneTime expected date must match provided explicit date.");
                }
            }

            var inactiveStage = stages.SingleOrDefault(s => s.Status == CropSeasonStageStatus.NotStarted);
            Assert.That(inactiveStage, Is.Not.Null, "Exactly one stage must be inactive/pending (NotStarted).");
            if (inactiveStage is not null)
            {
                Assert.That(inactiveStage.SeasonalStageId, Is.EqualTo(env.SecondSeasonalStageId), "Inactive stage must correspond to baseline second seasonal stage ID.");
                Assert.That(inactiveStage.StageOrder, Is.EqualTo(2), "Inactive stage order must be 2.");
                Assert.That(inactiveStage.ExpectedCares, Is.Empty, "Inactive stage must have 0 expected cares (no surplus cares).");
            }

            var totalCaresCount = stages.Sum(s => s.ExpectedCares.Count);
            Assert.That(totalCaresCount, Is.EqualTo(2), "Total expected cares across all stages must be exactly 2.");

            Assert.That(Convert.ToBase64String(persistedSeason.RowVersion), Is.Not.EqualTo(created.RowVersion), "Persisted token must be updated by winner and differ from initial created token.");

            if (okDto is not null)
            {
                Assert.That(Convert.ToBase64String(persistedSeason.RowVersion), Is.EqualTo(okDto.RowVersion), "Persisted token must match winner DTO token.");
                Assert.That(okDto.LifecycleVersion, Is.EqualTo(1), "Winner DTO lifecycle version must be 1.");
            }
        });
    }

    [Test]
    public async Task ApplyCarePlan_UniqueStageViolation_WhenPersistedTokenUnchanged_ReturnsUniqueConstraintViolation()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            SeasonName: "Unique Stage Unchanged Token Negative Proof",
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var season = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        db.Attach(season);
        db.Entry(season).Property(x => x.SeasonName).IsModified = true;
        db.Entry(season).Property(x => x.RowVersion).OriginalValue = season.RowVersion;

        var dummyPlan = (SeasonalCarePlan)Activator.CreateInstance(
            typeof(SeasonalCarePlan),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), season.Id, 1, new DateOnly(2026, 11, 15)],
            null)!;
        db.Set<SeasonalCarePlan>().Add(dummyPlan);

        var stage1 = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), season.Id, env.SeasonalStageId, 1, "Duplicate Stage Order 1A", new DateOnly(2026, 12, 15)],
            null)!;
        var stage2 = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), season.Id, env.SeasonalStageId, 1, "Duplicate Stage Order 1B", new DateOnly(2026, 12, 20)],
            null)!;
        await db.Set<CropSeasonStage>().AddRangeAsync(stage1, stage2);

        var saveResult = await uow.SaveChangesAsync();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshPlansCount = await verifyDb.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == created.Id);
        var freshStagesCount = await verifyDb.CropSeasonStages.CountAsync(s => s.CropSeasonId == created.Id);
        var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);

        Assert.Multiple(() =>
        {
            Assert.That(saveResult.IsFailure, Is.True);
            Assert.That(saveResult.Error.Code, Is.EqualTo("Common.UniqueConstraintViolation"));
            Assert.That(freshPlansCount, Is.EqualTo(0), "Rollback must ensure no plan was persisted.");
            Assert.That(freshStagesCount, Is.EqualTo(0), "Rollback must ensure no stages were persisted.");
            Assert.That(freshSeason.RowVersion, Is.EqualTo(season.RowVersion), "Rollback must ensure season token is unchanged.");
        });
    }

    [Test]
    public async Task ApplyCarePlan_UniqueStageViolation_WhenOutsideApplyGraph_ReturnsUniqueConstraintViolation()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            SeasonName: "Unique Stage Outside Graph Negative Proof",
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var stage1 = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Outside Graph Stage 1A", new DateOnly(2026, 12, 15)],
            null)!;
        var stage2 = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Outside Graph Stage 1B", new DateOnly(2026, 12, 20)],
            null)!;
        await db.Set<CropSeasonStage>().AddRangeAsync(stage1, stage2);

        var saveResult = await uow.SaveChangesAsync();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshStagesCount = await verifyDb.CropSeasonStages.CountAsync(s => s.CropSeasonId == created.Id);
        var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);

        Assert.Multiple(() =>
        {
            Assert.That(saveResult.IsFailure, Is.True);
            Assert.That(saveResult.Error.Code, Is.EqualTo("Common.UniqueConstraintViolation"));
            Assert.That(freshStagesCount, Is.EqualTo(0), "Rollback must ensure no stages were persisted.");
            Assert.That(freshSeason.RowVersion, Is.Not.Null, "Season token exists in DB.");
        });
    }

    [Test]
    public async Task ApplyCarePlan_UniquePlanViolation_WhenPersistedTokenChangedAndApplyGraph_ReturnsConcurrencyConflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            SeasonName: "Plan Race Changed Token Proof",
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var seededPlanId = Guid.NewGuid();
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seededPlan = (SeasonalCarePlan)Activator.CreateInstance(
                typeof(SeasonalCarePlan),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [seededPlanId, created.Id, 1, new DateOnly(2026, 11, 15)],
                null)!;
            seedDb.Set<SeasonalCarePlan>().Add(seededPlan);
            await seedDb.SaveChangesAsync();
        }

        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var baselinePlansCount = await preDb.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == created.Id);
            Assert.That(baselinePlansCount, Is.EqualTo(1), "Precondition: baseline seeded plan exists.");
            var baselineSeason = await preDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
            Assert.That(baselineSeason.RowVersion, Is.Not.Null);
        }

        _factory.PlanUniqueObserver.Reset();
        ApplicationDbContext? targetContext = null;
        var postRollbackInterceptor = new PostRollbackMutationInterceptor(
            ctx => targetContext is not null && ReferenceEquals(ctx, targetContext),
            async () =>
            {
                using var advanceScope = _factory.Services.CreateScope();
                var advanceDb = advanceScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var advanceSeason = await advanceDb.CropSeasons.SingleAsync(s => s.Id == created.Id);
                advanceDb.Entry(advanceSeason).Property(x => x.SeasonName).CurrentValue = "Mutated Season Name After Rollback";
                await advanceDb.SaveChangesAsync();
            });

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(postRollbackInterceptor);
            });
        });

        try
        {
            using var scope2 = customFactory.Services.CreateScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            targetContext = db2;
            var uow2 = scope2.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var seasonEntry = await db2.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
            var originalToken = seasonEntry.RowVersion;

            db2.Attach(seasonEntry);
            db2.Entry(seasonEntry).Property(x => x.SeasonName).IsModified = true;
            db2.Entry(seasonEntry).Property(x => x.RowVersion).OriginalValue = originalToken;

            var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
                typeof(SeasonalCarePlan),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
                null)!;
            db2.Set<SeasonalCarePlan>().Add(candidatePlan);

            var stage = (CropSeasonStage)Activator.CreateInstance(
                typeof(CropSeasonStage),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Apply Stage", new DateOnly(2026, 12, 15)],
                null)!;
            db2.Set<CropSeasonStage>().Add(stage);

            var saveResult = await uow2.SaveChangesAsync();

            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var freshPlans = await verifyDb.SeasonalCarePlans.Where(p => p.CropSeasonId == created.Id).ToListAsync();
            var freshStagesCount = await verifyDb.CropSeasonStages.CountAsync(s => s.CropSeasonId == created.Id);
            var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);

            Assert.Multiple(() =>
            {
                Assert.That(postRollbackInterceptor.HookExecuted, Is.True, "Post-rollback hook must execute.");
                Assert.That(_factory.PlanUniqueObserver.Failed, Is.True, "Observer must capture save failure.");
                Assert.That(_factory.PlanUniqueObserver.IsDbUpdateException, Is.True, "Failure must be real DbUpdateException.");
                Assert.That(_factory.PlanUniqueObserver.SqlNumber, Is.EqualTo(2601).Or.EqualTo(2627), "Failure must be real SQL Server unique error 2601/2627.");
                Assert.That(_factory.PlanUniqueObserver.MessageContainsPlanUniqueConstraint, Is.True, "Failure must be on UQ_SeasonalCarePlan_CropSeason.");
                Assert.That(_factory.PlanUniqueObserver.HasFailingAddedPlanEntry, Is.True, "Failing entry must be Added SeasonalCarePlan.");
                Assert.That(_factory.PlanUniqueObserver.FailingPlanCropSeasonId, Is.EqualTo(created.Id), "Failing plan CropSeasonId must match target season.");

                Assert.That(saveResult.IsFailure, Is.True);
                Assert.That(saveResult.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
                Assert.That(freshPlans.Count, Is.EqualTo(1), "Rollback must ensure baseline seeded plan is preserved and candidate plan was not persisted.");
                Assert.That(freshPlans[0].Id, Is.EqualTo(seededPlanId), "Persisted plan must be the baseline seeded plan.");
                Assert.That(freshStagesCount, Is.EqualTo(0), "Rollback must ensure no candidate stages were persisted.");
                Assert.That(freshSeason.RowVersion, Is.Not.EqualTo(originalToken), "Persisted token was updated in DB after rollback by intentional mutation hook.");
            });
        }
        finally
        {
            _factory.PlanUniqueObserver.Reset();
        }
    }

    [Test]
    public async Task ApplyCarePlan_UniquePlanViolation_WhenPersistedTokenUnchanged_ReturnsCarePlanAlreadyApplied()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            SeasonName: "Plan Unchanged Token Proof",
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var seededPlanId = Guid.NewGuid();
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seededPlan = (SeasonalCarePlan)Activator.CreateInstance(
                typeof(SeasonalCarePlan),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [seededPlanId, created.Id, 1, new DateOnly(2026, 11, 15)],
                null)!;
            seedDb.Set<SeasonalCarePlan>().Add(seededPlan);
            await seedDb.SaveChangesAsync();
        }

        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var baselinePlansCount = await preDb.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == created.Id);
            Assert.That(baselinePlansCount, Is.EqualTo(1), "Precondition: baseline seeded plan exists.");
            var baselineSeason = await preDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
            Assert.That(baselineSeason.RowVersion, Is.Not.Null);
        }

        _factory.PlanUniqueObserver.Reset();

        try
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var season = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
            var originalToken = season.RowVersion;

            db.Attach(season);
            db.Entry(season).Property(x => x.SeasonName).IsModified = true;
            db.Entry(season).Property(x => x.RowVersion).OriginalValue = originalToken;

            var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
                typeof(SeasonalCarePlan),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
                null)!;
            db.Set<SeasonalCarePlan>().Add(candidatePlan);

            var stage = (CropSeasonStage)Activator.CreateInstance(
                typeof(CropSeasonStage),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Apply Stage", new DateOnly(2026, 12, 15)],
                null)!;
            db.Set<CropSeasonStage>().Add(stage);

            var saveResult = await uow.SaveChangesAsync();

            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var freshPlans = await verifyDb.SeasonalCarePlans.Where(p => p.CropSeasonId == created.Id).ToListAsync();
            var freshStagesCount = await verifyDb.CropSeasonStages.CountAsync(s => s.CropSeasonId == created.Id);
            var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);

            Assert.Multiple(() =>
            {
                Assert.That(_factory.PlanUniqueObserver.Failed, Is.True, "Observer must capture save failure.");
                Assert.That(_factory.PlanUniqueObserver.IsDbUpdateException, Is.True, "Failure must be real DbUpdateException.");
                Assert.That(_factory.PlanUniqueObserver.SqlNumber, Is.EqualTo(2601).Or.EqualTo(2627), "Failure must be real SQL Server unique error 2601/2627.");
                Assert.That(_factory.PlanUniqueObserver.MessageContainsPlanUniqueConstraint, Is.True, "Failure must be on UQ_SeasonalCarePlan_CropSeason.");
                Assert.That(_factory.PlanUniqueObserver.HasFailingAddedPlanEntry, Is.True, "Failing entry must be Added SeasonalCarePlan.");
                Assert.That(_factory.PlanUniqueObserver.FailingPlanCropSeasonId, Is.EqualTo(created.Id), "Failing plan CropSeasonId must match target season.");

                Assert.That(saveResult.IsFailure, Is.True);
                Assert.That(saveResult.Error.Code, Is.EqualTo("CropSeason.CarePlanAlreadyApplied"));
                Assert.That(freshPlans.Count, Is.EqualTo(1), "Rollback must ensure baseline seeded plan is preserved and candidate plan was not persisted.");
                Assert.That(freshPlans[0].Id, Is.EqualTo(seededPlanId), "Persisted plan must be the baseline seeded plan.");
                Assert.That(freshStagesCount, Is.EqualTo(0), "Rollback must ensure no candidate stages were persisted.");
                Assert.That(freshSeason.RowVersion, Is.EqualTo(originalToken), "Rollback must ensure season token is unchanged.");
            });
        }
        finally
        {
            _factory.PlanUniqueObserver.Reset();
        }
    }

    [Test]
    public async Task ApplyCarePlan_UniquePlanViolation_WhenOutsideApplyGraph_ReturnsCarePlanAlreadyApplied()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            SeasonName: "Plan Outside Graph Proof",
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var seededPlanId = Guid.NewGuid();
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seededPlan = (SeasonalCarePlan)Activator.CreateInstance(
                typeof(SeasonalCarePlan),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [seededPlanId, created.Id, 1, new DateOnly(2026, 11, 15)],
                null)!;
            seedDb.Set<SeasonalCarePlan>().Add(seededPlan);
            await seedDb.SaveChangesAsync();
        }

        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var baselinePlansCount = await preDb.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == created.Id);
            Assert.That(baselinePlansCount, Is.EqualTo(1), "Precondition: baseline seeded plan exists.");
        }

        _factory.PlanUniqueObserver.Reset();

        try
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
                typeof(SeasonalCarePlan),
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
                null)!;
            db.Set<SeasonalCarePlan>().Add(candidatePlan);

            var saveResult = await uow.SaveChangesAsync();

            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var freshPlans = await verifyDb.SeasonalCarePlans.Where(p => p.CropSeasonId == created.Id).ToListAsync();
            var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);

            Assert.Multiple(() =>
            {
                Assert.That(_factory.PlanUniqueObserver.Failed, Is.True, "Observer must capture save failure.");
                Assert.That(_factory.PlanUniqueObserver.IsDbUpdateException, Is.True, "Failure must be real DbUpdateException.");
                Assert.That(_factory.PlanUniqueObserver.SqlNumber, Is.EqualTo(2601).Or.EqualTo(2627), "Failure must be real SQL Server unique error 2601/2627.");
                Assert.That(_factory.PlanUniqueObserver.MessageContainsPlanUniqueConstraint, Is.True, "Failure must be on UQ_SeasonalCarePlan_CropSeason.");

                Assert.That(saveResult.IsFailure, Is.True);
                Assert.That(saveResult.Error.Code, Is.EqualTo("CropSeason.CarePlanAlreadyApplied"));
                Assert.That(freshPlans.Count, Is.EqualTo(1), "Rollback must ensure baseline seeded plan is preserved and candidate plan was not persisted.");
                Assert.That(freshPlans[0].Id, Is.EqualTo(seededPlanId), "Persisted plan must be the baseline seeded plan.");
                Assert.That(freshSeason.RowVersion, Is.Not.Null, "Season token exists in DB.");
            });
        }
        finally
        {
            _factory.PlanUniqueObserver.Reset();
        }
    }

    [Test]
    public async Task ApplyCarePlan_DeterministicPersistenceFault_Returns500ProblemDetailsAndRollsBackAllMutations()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Lỗi Persistence Rollback",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var faultInterceptor = new PrecommitFaultInterceptor(ctx =>
            ctx?.ChangeTracker.Entries<CropSeason>().Any(s => s.Entity.Id == created.Id) == true);

        using var faultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(faultInterceptor);
            });
        });

        using var faultClient = faultFactory.CreateClient();
        faultClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        var response = await faultClient.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("status").GetInt32(), Is.EqualTo(500));
        Assert.That(problem.TryGetProperty("traceId", out _), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(faultInterceptor.HookReached, Is.True, "Precommit hook must have been reached before commit.");
            Assert.That(faultInterceptor.ExecutedWritesCount, Is.GreaterThan(0), "SQL writes must have been executed against the database before faulting.");
            Assert.That(faultInterceptor.FaultedTransaction, Is.Not.Null, "Target transaction must have been captured before commit.");
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var reloadedSeason = await verifyDb.CropSeasons
            .Include(s => s.CarePlan)
            .Include(s => s.Stages)
            .AsNoTracking()
            .SingleAsync(s => s.Id == created.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloadedSeason.CarePlan, Is.Null, "CarePlan must not be committed on persistence fault.");
            Assert.That(reloadedSeason.Stages, Is.Empty, "Stages must not be committed on persistence fault.");
            Assert.That(Convert.ToBase64String(reloadedSeason.RowVersion), Is.EqualTo(created.RowVersion), "RowVersion must remain unchanged.");
        });

        var auditsCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == created.Id && h.Action == "Update");
        Assert.That(auditsCount, Is.EqualTo(0), "All audit records must be 100% rolled back on persistence fault.");
    }

    [Test]
    public async Task ApplyCarePlan_MissingOneTimeDate_Returns400OneTimeExpectedDateRequired()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Thiếu OneTime",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // Omit oneTimeDates when baseline contains a OneTime action
        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>()
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var problem = await applyResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.OneTimeExpectedDateRequired"));
    }

    [Test]
    public async Task ApplyCarePlan_RecurringOnlyCareActions_SucceedsWithEmptyOrOmittedMaps()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        // Subcase A: Apply with explicit empty dictionaries {}
        var recurringOnlyA = await SeedRecurringOnlyLifecycleAsync(env.OrchardId, env.ZoneId);

        var createCmdA = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: recurringOnlyA.VarietyId,
            CurrentLifecycleStageId: recurringOnlyA.StageId,
            BaselineLifecycleId: recurringOnlyA.LifecycleId,
            InitialSeasonalStageId: recurringOnlyA.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Chỉ Định Kỳ Empty Map",
            EndDate: null);

        var createRespA = await _client.PostAsJsonAsync("/api/crop-seasons", createCmdA);
        Assert.That(createRespA.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdA = (await createRespA.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var applyReqA = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = createdA.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>(),
            ExpectedReviewDates = new Dictionary<Guid, DateOnly>()
        };

        var applyRespA = await _client.PostAsJsonAsync($"/api/crop-seasons/{createdA.Id}/care-plan", applyReqA);
        Assert.That(applyRespA.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var appliedA = (await applyRespA.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(JsonOptions))!;
        Assert.That(appliedA.ActiveStage.ExpectedCares, Has.Count.EqualTo(1));
        Assert.That(appliedA.Warnings, Is.Empty);

        // Subcase B: Apply with completely omitted maps on wire (JSON has only rowVersion)
        var recurringOnlyB = await SeedRecurringOnlyLifecycleAsync(env.OrchardId, env.ZoneId);

        var createCmdB = createCmdA with
        {
            VarietyId = recurringOnlyB.VarietyId,
            CurrentLifecycleStageId = recurringOnlyB.StageId,
            BaselineLifecycleId = recurringOnlyB.LifecycleId,
            InitialSeasonalStageId = recurringOnlyB.SeasonalStageId,
            SeasonName = "Vụ Chỉ Định Kỳ Omitted Maps"
        };

        var createRespB = await _client.PostAsJsonAsync("/api/crop-seasons", createCmdB);
        Assert.That(createRespB.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdB = (await createRespB.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var wireJson = $"{{\"rowVersion\":\"{createdB.RowVersion}\"}}";
        using var content = new StringContent(wireJson, Encoding.UTF8, "application/json");
        var applyRespB = await _client.PostAsync($"/api/crop-seasons/{createdB.Id}/care-plan", content);
        Assert.That(applyRespB.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var appliedB = (await applyRespB.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(JsonOptions))!;
        Assert.That(appliedB.ActiveStage.ExpectedCares, Has.Count.EqualTo(1));
        Assert.That(appliedB.Warnings, Is.Empty);
    }

    [Test]
    public async Task ApplyCarePlan_InitialStageWithNoCareActions_Returns200WithWarning()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);
        var emptyStage = await SeedEmptyActionsLifecycleAsync(env.OrchardId, env.ZoneId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: emptyStage.VarietyId,
            CurrentLifecycleStageId: emptyStage.StageId,
            BaselineLifecycleId: emptyStage.LifecycleId,
            InitialSeasonalStageId: emptyStage.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Không Tác Vụ",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = null,
            ExpectedReviewDates = null
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var applied = (await applyResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(JsonOptions))!;
        Assert.That(applied.ActiveStage.ExpectedCares, Is.Empty);
        Assert.That(applied.Warnings, Does.Contain("Initial seasonal stage contains no care actions."));
    }

    [Test]
    public async Task ApplyCarePlan_InvalidCareActionInOneTimeDates_Returns400InvalidCareAction()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Action ID Sai",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [Guid.NewGuid()] = new DateOnly(2026, 11, 20)
            }
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var problem = await applyResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.InvalidCareActionInOneTimeDates"));
    }

    [Test]
    public async Task ApplyCarePlan_InvalidSeasonalStageInExpectedReviewDates_Returns400InvalidStage()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Stage ID Sai",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            },
            ExpectedReviewDates = new Dictionary<Guid, DateOnly>
            {
                [Guid.NewGuid()] = new DateOnly(2026, 12, 1)
            }
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var problem = await applyResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.InvalidSeasonalStageInExpectedReviewDates"));
    }

    [Test]
    public async Task ApplyCarePlan_DatesOutOfBounds_Returns400InvalidDates()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Date Out of Range",
            EndDate: new DateOnly(2027, 5, 15));

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // 1. OneTimeDate earlier than StartDate (2026-11-10 < 2026-11-15)
        var earlyApplyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 10)
            }
        };

        var earlyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", earlyApplyReq);
        Assert.That(earlyResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var earlyProblem = await earlyResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(earlyProblem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.InvalidDates"));

        // 2. ExpectedReviewDate later than EndDate (2027-06-01 > 2027-05-15)
        var lateApplyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            },
            ExpectedReviewDates = new Dictionary<Guid, DateOnly>
            {
                [env.SeasonalStageId] = new DateOnly(2027, 6, 1)
            }
        };

        var lateResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", lateApplyReq);
        Assert.That(lateResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var lateProblem = await lateResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(lateProblem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.InvalidDates"));
    }

    [Test]
    public async Task ApplyCarePlan_SecondAttempt_Returns409CarePlanAlreadyApplied()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Trùng Kế Hoạch",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        var applyResp1 = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var applied1 = (await applyResp1.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(JsonOptions))!;

        // Calling again with the new rowVersion returns 409 CarePlanAlreadyApplied
        var applyResp2 = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq with { RowVersion = applied1.RowVersion });
        Assert.That(applyResp2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var problem = await applyResp2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.CarePlanAlreadyApplied"));
    }

    [Test]
    public async Task ApplyCarePlan_StaleRowVersion_Returns409ConcurrencyConflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Stale Token",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }),
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var problem = await applyResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
    }

    [Test]
    public async Task ApplyCarePlan_UnownedSeason_Returns404NotFoundMasking()
    {
        var (token1, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token2, _, _, _, user2) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var env1 = await SeedEnvironmentAsync(user1);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env1.OrchardId,
            ZoneId: env1.ZoneId,
            VarietyId: env1.VarietyId,
            CurrentLifecycleStageId: env1.StageId,
            BaselineLifecycleId: env1.LifecycleId,
            InitialSeasonalStageId: env1.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Thuộc User 1",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // User 2 attempts to apply care plan to User 1's season
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = created.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env1.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{created.Id}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetById_ValidSeason_Returns200WithFullDetailDto()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Đọc Chi Tiết",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var getResp = await _client.GetAsync($"/api/crop-seasons/{created.Id}");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detail = await getResp.Content.ReadFromJsonAsync<CropSeasonDetailDto>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.Id, Is.EqualTo(created.Id));
        Assert.That(detail.MemberOrchardId, Is.EqualTo(env.OrchardId));
        Assert.That(detail.ZoneId, Is.EqualTo(env.ZoneId));
        Assert.That(detail.VarietyId, Is.EqualTo(env.VarietyId));
        Assert.That(detail.InitialSeasonalStageId, Is.EqualTo(env.SeasonalStageId));
        Assert.That(detail.BaselineLifecycleId, Is.EqualTo(env.LifecycleId));
        Assert.That(detail.HasCarePlan, Is.False);
        Assert.That(detail.Stages, Is.Empty);
    }

    [Test]
    public async Task GetById_UnownedSeason_Returns404NotFoundMasking()
    {
        var (token1, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token2, _, _, _, user2) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var env1 = await SeedEnvironmentAsync(user1);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env1.OrchardId,
            ZoneId: env1.ZoneId,
            VarietyId: env1.VarietyId,
            CurrentLifecycleStageId: env1.StageId,
            BaselineLifecycleId: env1.LifecycleId,
            InitialSeasonalStageId: env1.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Bảo Mật Chi Tiết",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // User 2 attempts to get User 1's season detail
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        var getResp = await _client.GetAsync($"/api/crop-seasons/{created.Id}");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetPaged_ValidQuery_Returns200WithPaginationMetadata()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Phân Trang",
            EndDate: null);

        await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);

        var getPagedResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageNumber=1&pageSize=10");
        Assert.That(getPagedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var pagedResult = await getPagedResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(pagedResult, Is.Not.Null);
        Assert.That(pagedResult!.Metadata.TotalCount, Is.GreaterThanOrEqualTo(1));
        Assert.That(pagedResult.Items, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(pagedResult.Items[0].SeasonName, Is.EqualTo("Vụ Phân Trang"));
    }

    [Test]
    public async Task GetPaged_UnownedOrchard_Returns404NotFoundMasking()
    {
        var (token1, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token2, _, _, _, user2) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var env1 = await SeedEnvironmentAsync(user1);

        // User 2 queries crop seasons using User 1's OrchardId
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        var getPagedResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env1.OrchardId}");
        Assert.That(getPagedResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetPaged_FilteringAndDefaultPageSize_ReturnsExpectedItems()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(userId);
        var v2 = await SeedSecondVarietyInZoneAsync(env.OrchardId, env.ZoneId);
        var zone2Id = await SeedSecondZoneWithPlantAsync(env.OrchardId, env.VarietyId);

        // Season 1: Zone 1, Variety 1, StartDate = 2026-11-15
        var createCmd1 = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ 1 Zone 1",
            EndDate: null);

        var createResp1 = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd1);
        Assert.That(createResp1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created1 = (await createResp1.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // Season 2: Zone 1, Variety 2, StartDate = 2026-11-15 (same StartDate for tie-breaker proof)
        var createCmd2 = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: v2.VarietyId,
            CurrentLifecycleStageId: v2.StageId,
            BaselineLifecycleId: v2.LifecycleId,
            InitialSeasonalStageId: v2.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ 2 Zone 1",
            EndDate: null);

        var createResp2 = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd2);
        Assert.That(createResp2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created2 = (await createResp2.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // Season 3: Zone 2, Variety 1, StartDate = 2026-11-01 (older StartDate)
        var createCmd3 = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: zone2Id,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 1),
            SeasonName: "Vụ 3 Zone 2",
            EndDate: null);

        var createResp3 = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd3);
        Assert.That(createResp3.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created3 = (await createResp3.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        // 1. Omitted pageSize defaults to 10
        var defaultPageSizeResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}");
        Assert.That(defaultPageSizeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var defaultPageResult = await defaultPageSizeResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(defaultPageResult!.Metadata.PageSize, Is.EqualTo(10), "Default pageSize must be 10.");
        Assert.That(defaultPageResult.Metadata.TotalCount, Is.EqualTo(3), "TotalCount must reflect all 3 seeded seasons.");
        Assert.That(defaultPageResult.Items, Has.Count.EqualTo(3));

        // 2. Query with status=Active returns active seasons
        var activeResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&status=Active");
        Assert.That(activeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var activeResult = await activeResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(activeResult!.Items.All(i => i.Status == "Active"), Is.True);
        Assert.That(activeResult.Items, Has.Count.EqualTo(3));

        // 3. Query with status=Closed returns empty
        var closedResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&status=Closed");
        Assert.That(closedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var closedResult = await closedResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(closedResult!.Items, Is.Empty);

        // 4. Query with varietyId filter
        var varietyFilterResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&varietyId={v2.VarietyId}");
        Assert.That(varietyFilterResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var varietyFilterResult = await varietyFilterResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(varietyFilterResult!.Items, Has.Count.EqualTo(1));
        Assert.That(varietyFilterResult.Items[0].SeasonName, Is.EqualTo("Vụ 2 Zone 1"));

        // 5. Query with zoneId filter
        var zoneFilterResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&zoneId={zone2Id}");
        Assert.That(zoneFilterResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var zoneFilterResult = await zoneFilterResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(zoneFilterResult!.Items, Has.Count.EqualTo(1));
        Assert.That(zoneFilterResult.Items[0].ZoneId, Is.EqualTo(zone2Id));
        Assert.That(zoneFilterResult.Items[0].SeasonName, Is.EqualTo("Vụ 3 Zone 2"));

        // 6. Multi-page pagination with stable tie-breaker (ORDER BY StartDate DESC, Id ASC)
        var page1Resp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize=2&pageNumber=1");
        Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page1Result = await page1Resp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(page1Result!.Items, Has.Count.EqualTo(2));
        Assert.That(page1Result.Metadata.PageNumber, Is.EqualTo(1));
        Assert.That(page1Result.Metadata.TotalPages, Is.EqualTo(2));
        Assert.That(page1Result.Metadata.HasPreviousPage, Is.False);
        Assert.That(page1Result.Metadata.HasNextPage, Is.True);

        // Both page 1 items have StartDate = 2026-11-15, tie-broken by Id ASC (SqlGuid uses SQL Server uniqueidentifier ordering)
        Assert.That(page1Result.Items[0].StartDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
        Assert.That(page1Result.Items[1].StartDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
        Assert.That(new System.Data.SqlTypes.SqlGuid(page1Result.Items[0].Id).CompareTo(new System.Data.SqlTypes.SqlGuid(page1Result.Items[1].Id)), Is.LessThan(0), "Tie-breaker must stably sort by Id ASC when StartDate is identical.");

        var page2Resp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize=2&pageNumber=2");
        Assert.That(page2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page2Result = await page2Resp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(page2Result!.Items, Has.Count.EqualTo(1));
        Assert.That(page2Result.Metadata.PageNumber, Is.EqualTo(2));
        Assert.That(page2Result.Metadata.HasPreviousPage, Is.True);
        Assert.That(page2Result.Metadata.HasNextPage, Is.False);
        Assert.That(page2Result.Items[0].StartDate, Is.EqualTo(new DateOnly(2026, 11, 1)));
        Assert.That(page2Result.Items[0].Id, Is.EqualTo(created3.Id));

        var page1Ids = page1Result.Items.Select(i => i.Id).ToHashSet();
        Assert.That(page1Ids.Contains(page2Result.Items[0].Id), Is.False, "Page 1 and Page 2 must be strictly disjoint, confirming stable pagination.");

        // 7. Offset overflow (pageNumber = 999) returns 200 with empty items list and valid pagination metadata
        var overflowResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize=10&pageNumber=999");
        Assert.That(overflowResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overflowResult = await overflowResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(JsonOptions);
        Assert.That(overflowResult!.Items, Is.Empty, "Offset overflow must return empty list.");
        Assert.That(overflowResult.Metadata.PageNumber, Is.EqualTo(999));
        Assert.That(overflowResult.Metadata.TotalCount, Is.EqualTo(3));
        Assert.That(overflowResult.Metadata.TotalPages, Is.EqualTo(1));
        Assert.That(overflowResult.Metadata.HasPreviousPage, Is.True);
        Assert.That(overflowResult.Metadata.HasNextPage, Is.False);
    }

    [Test]
    public async Task ApplyCarePlan_WhenExistingDatabaseTransactionPresent_ThrowsInvalidOperationExceptionFailClosed()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Kiểm Tra External Tx Rejection",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var season = await db.CropSeasons.SingleAsync(s => s.Id == created.Id);
        var originalToken = (byte[])db.Entry(season).Property(x => x.RowVersion).OriginalValue!;
        db.Entry(season).Property(x => x.SeasonName).IsModified = true;

        var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
            typeof(SeasonalCarePlan),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
            null)!;
        db.Set<SeasonalCarePlan>().Add(candidatePlan);

        var stage = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Apply Stage", new DateOnly(2026, 12, 15)],
            null)!;
        db.Set<CropSeasonStage>().Add(stage);

        // Begin an external transaction on the db context
        await using var externalTx = await db.Database.BeginTransactionAsync();

        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await uow.SaveChangesAsync();
        });

        Assert.That(ex!.Message, Does.Contain("existing transaction was detected"));

        // Verify caller ownership is preserved: external transaction is still active and can be rolled back without error
        Assert.That(db.Database.CurrentTransaction, Is.Not.Null);
        Assert.DoesNotThrowAsync(async () => await externalTx.RollbackAsync());

        // Verify pre-DML rejection: no SQL DML was executed, database invariants unchanged in fresh context
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persistedSeason.SeasonName, Is.EqualTo("Vụ Kiểm Tra External Tx Rejection"));
            Assert.That(persistedSeason.RowVersion, Is.EqualTo(originalToken));
            Assert.That(verifyDb.SeasonalCarePlans.Any(p => p.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.CropSeasonStages.Any(s => s.CropSeasonId == created.Id), Is.False);
        });
    }

    [Test]
    public async Task ApplyCarePlan_WhenAmbientTransactionScopePresent_ThrowsInvalidOperationExceptionFailClosed()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Kiểm Tra Ambient Tx Rejection",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var season = await db.CropSeasons.SingleAsync(s => s.Id == created.Id);
        var originalToken = (byte[])db.Entry(season).Property(x => x.RowVersion).OriginalValue!;
        db.Entry(season).Property(x => x.SeasonName).IsModified = true;

        var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
            typeof(SeasonalCarePlan),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
            null)!;
        db.Set<SeasonalCarePlan>().Add(candidatePlan);

        var stage = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Apply Stage", new DateOnly(2026, 12, 15)],
            null)!;
        db.Set<CropSeasonStage>().Add(stage);

        // Create an ambient TransactionScope
        using (var scopeTx = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled))
        {
            var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await uow.SaveChangesAsync();
            });

            Assert.That(ex!.Message, Does.Contain("ambient TransactionScope was detected"));
            Assert.That(System.Transactions.Transaction.Current, Is.Not.Null);
        }

        // Verify pre-DML rejection: no SQL DML was executed, database invariants unchanged in fresh context
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persistedSeason.SeasonName, Is.EqualTo("Vụ Kiểm Tra Ambient Tx Rejection"));
            Assert.That(persistedSeason.RowVersion, Is.EqualTo(originalToken));
            Assert.That(verifyDb.SeasonalCarePlans.Any(p => p.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.CropSeasonStages.Any(s => s.CropSeasonId == created.Id), Is.False);
        });
    }

    [Test]
    public async Task ApplyCarePlan_WhenUnsupportedRootPropertyModified_ThrowsInvalidOperationExceptionFailClosed()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Kiểm Tra Unsupported Root Mutation Rejection",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var season = await db.CropSeasons.SingleAsync(s => s.Id == created.Id);
        var originalToken = (byte[])db.Entry(season).Property(x => x.RowVersion).OriginalValue!;
        // Modify SeasonName AND an unsupported property (e.g. EndDate)
        db.Entry(season).Property(x => x.SeasonName).IsModified = true;
        db.Entry(season).Property(x => x.EndDate).CurrentValue = new DateOnly(2027, 6, 30);
        db.Entry(season).Property(x => x.EndDate).IsModified = true;

        var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
            typeof(SeasonalCarePlan),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
            null)!;
        db.Set<SeasonalCarePlan>().Add(candidatePlan);

        var stage = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Apply Stage", new DateOnly(2026, 12, 15)],
            null)!;
        db.Set<CropSeasonStage>().Add(stage);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await uow.SaveChangesAsync();
        });

        Assert.That(ex!.Message, Does.Contain("unsupported modified properties").And.Contain(nameof(CropSeason.EndDate)));

        // Verify pre-DML rejection: no SQL DML was executed, database invariants unchanged in fresh context
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persistedSeason.SeasonName, Is.EqualTo("Vụ Kiểm Tra Unsupported Root Mutation Rejection"));
            Assert.That(persistedSeason.EndDate, Is.Null);
            Assert.That(persistedSeason.RowVersion, Is.EqualTo(originalToken));
            Assert.That(verifyDb.SeasonalCarePlans.Any(p => p.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.CropSeasonStages.Any(s => s.CropSeasonId == created.Id), Is.False);
        });
    }

    [Test]
    public async Task ApplyCarePlan_WhenCancelledAtSeamAfterRootTouch_RollsBackTransactionAndRestoresTracker()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Kiểm Tra Cancellation Rollback Tracker Restoration",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var coordinator = new SeamCoordinatorInterceptor();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(coordinator);
            });
        });

        using var scope = customFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var baselineAudits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == created.Id)
            .ToListAsync();
        Assert.That(baselineAudits, Has.Count.EqualTo(1), "Baseline Create audit record must exist.");
        Assert.That(baselineAudits[0].Action, Is.EqualTo("Create"));
        var baselineAuditId = baselineAudits[0].Id;

        var season = await db.CropSeasons.SingleAsync(s => s.Id == created.Id);
        var seasonEntry = db.Entry(season);
        var originalToken = (byte[])seasonEntry.Property(x => x.RowVersion).OriginalValue!;

        seasonEntry.Property(x => x.SeasonName).CurrentValue = "Tên Vụ Canceled After Root Touch";
        seasonEntry.Property(x => x.SeasonName).IsModified = true;

        var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
            typeof(SeasonalCarePlan),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
            null)!;
        db.Set<SeasonalCarePlan>().Add(candidatePlan);

        var stage = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Apply Stage", new DateOnly(2026, 12, 15)],
            null)!;
        db.Set<CropSeasonStage>().Add(stage);

        var candidateAudit = ChangeHistory.Create(
            entityType: nameof(CropSeason),
            entityId: created.Id,
            action: "Update",
            changedFields: "{\"SeasonName\":true}",
            oldValues: "{\"SeasonName\":\"Vụ Kiểm Tra Cancellation Rollback Tracker Restoration\"}",
            newValues: "{\"SeasonName\":\"Tên Vụ Canceled After Root Touch\"}",
            reason: "ApplyCarePlan",
            changedBy: userId,
            actorType: ActorType.User,
            changedAt: DateTimeOffset.UtcNow);
        db.Set<ChangeHistory>().Add(candidateAudit);

        using var cts = new CancellationTokenSource();
        coordinator.OnSavingChanges = () =>
        {
            // Root UPDATE has executed via connection.CreateCommand().
            // Trigger cancellation at the exact seam before child entities are saved in context.SaveChangesAsync(ct).
            cts.Cancel();
        };

        Assert.That(async () =>
        {
            await uow.SaveChangesAsync(cts.Token);
        }, Throws.InstanceOf<OperationCanceledException>());

        Assert.That(coordinator.SeamReached, Is.True, "Seam must be reached after root touch DML.");

        // Verify tracker restoration:
        Assert.Multiple(() =>
        {
            Assert.That(seasonEntry.State, Is.EqualTo(EntityState.Modified));
            Assert.That((byte[])seasonEntry.Property(x => x.RowVersion).CurrentValue!, Is.EqualTo(originalToken));
            Assert.That((byte[])seasonEntry.Property(x => x.RowVersion).OriginalValue!, Is.EqualTo(originalToken));
            Assert.That(seasonEntry.Property(x => x.SeasonName).IsModified, Is.True);
        });

        // Fresh context verification: root touch was rolled back, no child entities or audit records persisted
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persistedSeason.SeasonName, Is.EqualTo("Vụ Kiểm Tra Cancellation Rollback Tracker Restoration"), "Root touch must be rolled back to baseline name.");
            Assert.That(persistedSeason.RowVersion, Is.EqualTo(originalToken), "Root token must be rolled back to baseline token.");
            Assert.That(verifyDb.SeasonalCarePlans.Any(p => p.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.CropSeasonStages.Any(s => s.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.ChangeHistories.Any(h => h.Id == candidateAudit.Id), Is.False, "Audit candidate must not be committed on seam cancellation.");
            var freshAudits = verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == created.Id).ToList();
            Assert.That(freshAudits, Has.Count.EqualTo(1), "Baseline Create audit must be preserved.");
            Assert.That(freshAudits[0].Id, Is.EqualTo(baselineAuditId));
            Assert.That(freshAudits[0].Action, Is.EqualTo("Create"));
        });
    }

    [Test]
    public async Task ApplyCarePlan_WhenChildCollisionOccursAfterRootTouch_RollsBackTransactionAndRestoresTracker()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Kiểm Tra Child Collision Rollback",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var baselineAudits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == created.Id)
            .ToListAsync();
        Assert.That(baselineAudits, Has.Count.EqualTo(1), "Baseline Create audit record must exist.");
        Assert.That(baselineAudits[0].Action, Is.EqualTo("Create"));
        var baselineAuditId = baselineAudits[0].Id;

        var season = await db.CropSeasons.SingleAsync(s => s.Id == created.Id);
        var seasonEntry = db.Entry(season);
        var originalToken = (byte[])seasonEntry.Property(x => x.RowVersion).OriginalValue!;

        seasonEntry.Property(x => x.SeasonName).CurrentValue = "Mutated Season Name Candidate";
        seasonEntry.Property(x => x.SeasonName).IsModified = true;

        var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
            typeof(SeasonalCarePlan),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
            null)!;
        db.Set<SeasonalCarePlan>().Add(candidatePlan);

        // Add two stages with duplicate StageOrder = 1 for the same season to cause unique constraint violation
        // IX_CropSeasonStages_CropSeasonId_StageOrder during SaveChangesAsync
        var stage1 = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Duplicate Stage 1", new DateOnly(2026, 12, 15)],
            null)!;
        var stage2 = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Duplicate Stage 2", new DateOnly(2026, 12, 15)],
            null)!;
        db.Set<CropSeasonStage>().Add(stage1);
        db.Set<CropSeasonStage>().Add(stage2);

        var candidateAudit = ChangeHistory.Create(
            entityType: nameof(CropSeason),
            entityId: created.Id,
            action: "Update",
            changedFields: "{\"SeasonName\":true}",
            oldValues: "{\"SeasonName\":\"Vụ Kiểm Tra Child Collision Rollback\"}",
            newValues: "{\"SeasonName\":\"Mutated Season Name Candidate\"}",
            reason: "ApplyCarePlan",
            changedBy: userId,
            actorType: ActorType.User,
            changedAt: DateTimeOffset.UtcNow);
        db.Set<ChangeHistory>().Add(candidateAudit);

        var saveResult = await uow.SaveChangesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(saveResult.IsFailure, Is.True);
            Assert.That(saveResult.Error.Code, Is.EqualTo("Common.UniqueConstraintViolation"));

            // Tracker restored on failure
            Assert.That(seasonEntry.State, Is.EqualTo(EntityState.Modified));
            Assert.That((byte[])seasonEntry.Property(x => x.RowVersion).CurrentValue!, Is.EqualTo(originalToken));
            Assert.That((byte[])seasonEntry.Property(x => x.RowVersion).OriginalValue!, Is.EqualTo(originalToken));
            Assert.That(seasonEntry.Property(x => x.SeasonName).IsModified, Is.True);
        });

        // Fresh context invariants: root touch rolled back, child entities and audit history not persisted
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(freshSeason.SeasonName, Is.EqualTo("Vụ Kiểm Tra Child Collision Rollback"), "Root touch must be rolled back to original name.");
            Assert.That(freshSeason.RowVersion, Is.EqualTo(originalToken), "Root token must be rolled back to baseline token.");
            Assert.That(verifyDb.SeasonalCarePlans.Any(p => p.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.CropSeasonStages.Any(s => s.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.ChangeHistories.Any(h => h.Id == candidateAudit.Id), Is.False, "Candidate audit must be rolled back on child collision.");
            var freshAudits = verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == created.Id).ToList();
            Assert.That(freshAudits, Has.Count.EqualTo(1), "Baseline Create audit must be preserved.");
            Assert.That(freshAudits[0].Id, Is.EqualTo(baselineAuditId));
            Assert.That(freshAudits[0].Action, Is.EqualTo("Create"));
        });
    }

    [Test]
    public async Task ApplyCarePlan_WhenCommitOrAuditFailsAfterRootTouch_RollsBackTransactionAndRestoresTracker()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Kiểm Tra Commit Fault Rollback",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        var faultInterceptor = new PrecommitFaultInterceptor(ctx =>
            ctx?.ChangeTracker.Entries<CropSeason>().Any(s => s.Entity.Id == created.Id) == true);

        using var faultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(faultInterceptor);
            });
        });

        using var scope = faultFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var baselineAudits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == created.Id)
            .ToListAsync();
        Assert.That(baselineAudits, Has.Count.EqualTo(1), "Baseline Create audit record must exist.");
        Assert.That(baselineAudits[0].Action, Is.EqualTo("Create"));
        var baselineAuditId = baselineAudits[0].Id;

        var season = await db.CropSeasons.SingleAsync(s => s.Id == created.Id);
        var seasonEntry = db.Entry(season);
        var originalToken = (byte[])seasonEntry.Property(x => x.RowVersion).OriginalValue!;

        seasonEntry.Property(x => x.SeasonName).CurrentValue = "Mutated Season Name Before Commit Fault";
        seasonEntry.Property(x => x.SeasonName).IsModified = true;

        var candidatePlan = (SeasonalCarePlan)Activator.CreateInstance(
            typeof(SeasonalCarePlan),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, 1, new DateOnly(2026, 11, 15)],
            null)!;
        db.Set<SeasonalCarePlan>().Add(candidatePlan);

        var stage = (CropSeasonStage)Activator.CreateInstance(
            typeof(CropSeasonStage),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [Guid.NewGuid(), created.Id, env.SeasonalStageId, 1, "Valid Stage", new DateOnly(2026, 12, 15)],
            null)!;
        db.Set<CropSeasonStage>().Add(stage);

        var candidateAudit = ChangeHistory.Create(
            entityType: nameof(CropSeason),
            entityId: created.Id,
            action: "Update",
            changedFields: "{\"SeasonName\":true}",
            oldValues: "{\"SeasonName\":\"Vụ Kiểm Tra Commit Fault Rollback\"}",
            newValues: "{\"SeasonName\":\"Mutated Season Name Before Commit Fault\"}",
            reason: "ApplyCarePlan",
            changedBy: userId,
            actorType: ActorType.User,
            changedAt: DateTimeOffset.UtcNow);
        db.Set<ChangeHistory>().Add(candidateAudit);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await uow.SaveChangesAsync();
        });

        Assert.That(ex!.Message, Does.Contain("Simulated deterministic persistence fault"));
        Assert.That(faultInterceptor.HookReached, Is.True);
        Assert.That(faultInterceptor.ExecutedWritesCount, Is.GreaterThan(0), "Child save and audit candidate must participate in SQL writes before commit fault.");

        // Verify tracker restored
        Assert.Multiple(() =>
        {
            Assert.That(seasonEntry.State, Is.EqualTo(EntityState.Modified));
            Assert.That((byte[])seasonEntry.Property(x => x.RowVersion).CurrentValue!, Is.EqualTo(originalToken));
            Assert.That((byte[])seasonEntry.Property(x => x.RowVersion).OriginalValue!, Is.EqualTo(originalToken));
            Assert.That(seasonEntry.Property(x => x.SeasonName).IsModified, Is.True);
        });

        // Fresh context: root touch rolled back, child entities and audit history not persisted
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(freshSeason.SeasonName, Is.EqualTo("Vụ Kiểm Tra Commit Fault Rollback"), "Root touch must be rolled back.");
            Assert.That(freshSeason.RowVersion, Is.EqualTo(originalToken), "Root token must be unchanged.");
            Assert.That(verifyDb.SeasonalCarePlans.Any(p => p.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.CropSeasonStages.Any(s => s.CropSeasonId == created.Id), Is.False);
            Assert.That(verifyDb.ChangeHistories.Any(h => h.Id == candidateAudit.Id), Is.False, "Audit candidate must be rolled back when commit fault occurs.");
            var freshAudits = verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == created.Id).ToList();
            Assert.That(freshAudits, Has.Count.EqualTo(1), "Baseline Create audit must be preserved.");
            Assert.That(freshAudits[0].Id, Is.EqualTo(baselineAuditId));
            Assert.That(freshAudits[0].Action, Is.EqualTo("Create"));
        });
    }

    [Test]
    public async Task UnitOfWork_StandardSaveOutsideApplyCarePlan_SucceedsWithoutRootTouchInterference()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(userId);

        var createCmd = new CreateCropSeasonCommand(
            MemberOrchardId: env.OrchardId,
            ZoneId: env.ZoneId,
            VarietyId: env.VarietyId,
            CurrentLifecycleStageId: env.StageId,
            BaselineLifecycleId: env.LifecycleId,
            InitialSeasonalStageId: env.SeasonalStageId,
            StartDate: new DateOnly(2026, 11, 15),
            SeasonName: "Vụ Kiểm Tra Standard Save Outside ApplyCarePlan",
            EndDate: null);

        var createResp = await _client.PostAsJsonAsync("/api/crop-seasons", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var season = await db.CropSeasons.SingleAsync(s => s.Id == created.Id);
        var originalToken = (byte[])db.Entry(season).Property(x => x.RowVersion).OriginalValue!;

        // Modify season name standard update WITHOUT added SeasonalCarePlan or CropSeasonStage
        db.Entry(season).Property(x => x.SeasonName).CurrentValue = "Tên Vụ Sau Chuẩn Update";
        db.Entry(season).Property(x => x.SeasonName).IsModified = true;

        var saveResult = await uow.SaveChangesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(saveResult.IsSuccess, Is.True, "Standard save outside ApplyCarePlan must succeed.");
        });

        // Fresh context verification: season was updated normally through standard path
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(freshSeason.SeasonName, Is.EqualTo("Tên Vụ Sau Chuẩn Update"));
            Assert.That(freshSeason.RowVersion, Is.Not.EqualTo(originalToken), "RowVersion must be incremented by SQL Server.");
        });
    }

    private sealed record TestCropSeasonEnvironment(
        Guid OrchardId,
        Guid ZoneId,
        Guid VarietyId,
        Guid LifecycleId,
        Guid StageId,
        Guid SeasonalStageId,
        Guid RecurringActionId,
        Guid OneTimeActionId,
        Guid SecondSeasonalStageId = default);

    private async Task<TestCropSeasonEnvironment> SeedEnvironmentAsync(Guid ownerId, bool plantEnded = false)
    {
        var seededPlant = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId, plantAlreadyEnded: plantEnded);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var lifecycle = VarietyLifecycle.Create(seededPlant.OrchardId, seededPlant.VarietyId, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(1, "Kiến thiết cơ bản", "Hướng dẫn kỹ thuật").Value;
        var seasonalStage = stage.AddSeasonalStage(1, "Mùa thuận").Value;
        var seasonalStage2 = stage.AddSeasonalStage(2, "Mùa nghịch").Value;
        var recurringAction = seasonalStage.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null, "Tưới nước định kỳ").Value;
        var oneTimeAction = seasonalStage.AddCareAction("Fertilizing", CareActionRecurrence.OneTime, null, "Giai đoạn đầu", "Bón lót đầu vụ").Value;

        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        var position = await db.PlantPositions.Include(pp => pp.PlantingRow).SingleAsync(pp => pp.Id == seededPlant.PositionId);
        var zoneId = position.PlantingRow!.ZoneId;

        return new TestCropSeasonEnvironment(
            seededPlant.OrchardId,
            zoneId,
            seededPlant.VarietyId,
            lifecycle.Id,
            stage.Id,
            seasonalStage.Id,
            recurringAction.Id,
            oneTimeAction.Id,
            seasonalStage2.Id);
    }

    private async Task<(Guid VarietyId, Guid LifecycleId, Guid StageId, Guid SeasonalStageId)> SeedSecondVarietyInZoneAsync(
        Guid orchardId,
        Guid zoneId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = TimeProvider.System.GetVietnamToday();

        var fruitType = FruitType.Create($"Fruit2 {suffix}");
        var variety = Variety.Create(fruitType.Id, $"Buoi Da Xanh {suffix}");
        var rowLegacyCode = ($"ROW-V2-{suffix}").Trim().ToUpperInvariant();
        var row = PlantingRow.Create(zoneId, "Row V2",
            new GeometryFactory(new PrecisionModel(), 4326).CreateLineString([new Coordinate(106.13, 10.13), new Coordinate(106.27, 10.27)]));
        var position = PlantPosition.Create(row.Id, 1, new GeometryFactory(new PrecisionModel(), 4326).CreatePoint(new Coordinate(106.16, 10.16)));
        var plant = Plant.Create(position.Id, variety.Id, today.AddDays(-30), today).Value;

        var lifecycle = VarietyLifecycle.Create(orchardId, variety.Id, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(1, "Kiến thiết cơ bản V2", "Hướng dẫn kỹ thuật").Value;
        var seasonalStage = stage.AddSeasonalStage(1, "Mùa thuận V2").Value;

        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Varieties.Add(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        return (variety.Id, lifecycle.Id, stage.Id, seasonalStage.Id);
    }

    private async Task<Guid> SeedSecondZoneWithPlantAsync(Guid orchardId, Guid varietyId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = TimeProvider.System.GetVietnamToday();
        var gf = new GeometryFactory(new PrecisionModel(), 4326);

        var zoneLegacyCode = ($"ZN-02-{suffix}").Trim().ToUpperInvariant();
        var zone = Zone.Create(orchardId, "Zone 2",
            gf.CreatePolygon([
                new Coordinate(106.31, 10.31),
                new Coordinate(106.45, 10.31),
                new Coordinate(106.45, 10.45),
                new Coordinate(106.31, 10.45),
                new Coordinate(106.31, 10.31)
            ]));
        var rowLegacyCode = ($"ROW-Z2-{suffix}").Trim().ToUpperInvariant();
        var row = PlantingRow.Create(zone.Id, "Row Z2",
            gf.CreateLineString([new Coordinate(106.32, 10.32), new Coordinate(106.42, 10.42)]));
        var position = PlantPosition.Create(row.Id, 1, gf.CreatePoint(new Coordinate(106.35, 10.35)));
        var plant = Plant.Create(position.Id, varietyId, today.AddDays(-30), today).Value;

        db.Zones.Add(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        await db.SaveChangesAsync();

        return zone.Id;
    }

    private async Task<(Guid VarietyId, Guid LifecycleId, Guid StageId, Guid SeasonalStageId)> SeedDistinctVarietyInZoneWithLifecycleAsync(
        Guid orchardId,
        Guid zoneId,
        string namePrefix,
        Action<SeasonalStage>? configureStage = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = TimeProvider.System.GetVietnamToday();
        var gf = new GeometryFactory(new PrecisionModel(), 4326);

        var fruitType = FruitType.Create($"Fruit {suffix}");
        var variety = Variety.Create(fruitType.Id, $"{namePrefix} {suffix}");
        var rowLegacyCode = ($"ROW-{suffix}").Trim().ToUpperInvariant();
        var row = PlantingRow.Create(zoneId, $"Row {suffix}",
            gf.CreateLineString([new Coordinate(106.13, 10.13), new Coordinate(106.27, 10.27)]));
        var position = PlantPosition.Create(row.Id, 1, gf.CreatePoint(new Coordinate(106.16, 10.16)));
        var plant = Plant.Create(position.Id, variety.Id, today.AddDays(-30), today).Value;

        var lifecycle = VarietyLifecycle.Create(orchardId, variety.Id, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(1, $"{namePrefix} Stage", "Technical guidance").Value;
        var seasonalStage = stage.AddSeasonalStage(1, $"{namePrefix} Seasonal Stage").Value;

        configureStage?.Invoke(seasonalStage);

        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Varieties.Add(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        return (variety.Id, lifecycle.Id, stage.Id, seasonalStage.Id);
    }

    private Task<(Guid VarietyId, Guid LifecycleId, Guid StageId, Guid SeasonalStageId)> SeedRecurringOnlyLifecycleAsync(
        Guid orchardId,
        Guid zoneId) =>
        SeedDistinctVarietyInZoneWithLifecycleAsync(orchardId, zoneId, "Recurring Only", stage =>
        {
            stage.AddCareAction("Weeding", CareActionRecurrence.Recurring, 14, null, "Làm cỏ định kỳ");
        });

    private Task<(Guid VarietyId, Guid LifecycleId, Guid StageId, Guid SeasonalStageId)> SeedEmptyActionsLifecycleAsync(
        Guid orchardId,
        Guid zoneId) =>
        SeedDistinctVarietyInZoneWithLifecycleAsync(orchardId, zoneId, "Empty Actions");

    private sealed class ConcurrencyBarrierUnitOfWork(
        IUnitOfWork inner,
        ApplicationDbContext dbContext,
        Barrier barrier,
        TimeSpan timeout,
        ConcurrentBag<Guid>? capturedSeasonIds = null,
        DiagnosticDmlInterceptor? diagnosticInterceptor = null) : IUnitOfWork
    {
        public async Task<Result> SaveChangesAsync(CancellationToken ct = default)
        {
            if (diagnosticInterceptor != null)
            {
                dbContext.SaveChangesFailed += (_, args) =>
                {
                    var sqlEx = args.Exception as Microsoft.Data.SqlClient.SqlException
                        ?? args.Exception.InnerException as Microsoft.Data.SqlClient.SqlException;
                    var matchedConstraint = AllowedConstraints.FirstOrDefault(c =>
                        sqlEx != null && sqlEx.Message.Contains(c, StringComparison.OrdinalIgnoreCase)) ?? "NONE";
                    var ctxId = dbContext.ContextId.InstanceId.ToString();
                    diagnosticInterceptor.Messages.Enqueue(
                        $"[DIAG_SAVE_FAILED] ExType={args.Exception.GetType().Name} SqlNum={sqlEx?.Number} Constraint={matchedConstraint} CtxId={ctxId}");

                    var safeTree = FormatExceptionTreeSafe(args.Exception);
                    diagnosticInterceptor.Messages.Enqueue(
                        $"[DIAG_SAVE_FAILED_TREE] CtxId={ctxId} Tree=[{safeTree}]");
                };
            }

            if (capturedSeasonIds != null)
            {
                var seasonEntries = dbContext.ChangeTracker.Entries<CropSeason>()
                    .Where(e => e.State is EntityState.Added or EntityState.Modified);
                foreach (var entry in seasonEntries)
                {
                    if (!capturedSeasonIds.Contains(entry.Entity.Id))
                    {
                        capturedSeasonIds.Add(entry.Entity.Id);
                    }
                }
            }

            using var cts = new CancellationTokenSource(timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, cts.Token);
            barrier.SignalAndWait(linked.Token);

            var saveResult = await inner.SaveChangesAsync(ct);
            if (diagnosticInterceptor != null && saveResult.IsFailure)
            {
                var ctxId = dbContext.ContextId.InstanceId.ToString();
                diagnosticInterceptor.Messages.Enqueue(
                    $"[DIAG_UOW_RESULT] IsFailure=true ErrorCode={saveResult.Error.Code} CtxId={ctxId}");
            }

            return saveResult;
        }
    }

    private static readonly string[] AllowedTables =
    [
        "CropSeasons",
        "SeasonalCarePlans",
        "CropSeasonStages",
        "ExpectedCares",
        "ChangeHistories"
    ];

    private static readonly string[] AllowedConstraints =
    [
        "UQ_SeasonalCarePlan_CropSeason",
        "UQ_ActiveStage_Per_Season",
        "IX_CropSeasonStages_CropSeasonId_StageOrder",
        "PK_CropSeasonStages",
        "PK_SeasonalCarePlans",
        "PK_CropSeasons",
        "PK_ExpectedCares",
        "FK_CropSeasonStages_CropSeasons_CropSeasonId",
        "FK_ExpectedCares_CropSeasonStages_CropSeasonStageId",
        "FK_SeasonalCarePlans_CropSeasons_CropSeasonId"
    ];

    private static readonly Regex DmlStatementRegex = new(
        @"\b(?:(INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+(?:\[?dbo\]?\.)?\[?([A-Za-z0-9_]+)\]?|FROM\s+(?:\[?dbo\]?\.)?\[?([A-Za-z0-9_]+)\]?)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static string ParseBatchStatements(string? commandText)
    {
        if (string.IsNullOrWhiteSpace(commandText))
        {
            return "EMPTY";
        }

        var matches = DmlStatementRegex.Matches(commandText);
        if (matches.Count == 0)
        {
            return "NON_DML";
        }

        var tokens = new List<string>();
        foreach (Match m in matches)
        {
            string verb;
            string rawTable;

            if (m.Groups[1].Success)
            {
                var rawVerb = m.Groups[1].Value.Trim().ToUpperInvariant();
                verb = rawVerb.StartsWith("INSERT", StringComparison.Ordinal) ? "INSERT"
                    : rawVerb.StartsWith("UPDATE", StringComparison.Ordinal) ? "UPDATE"
                    : rawVerb.StartsWith("DELETE", StringComparison.Ordinal) ? "DELETE"
                    : "OTHER";
                rawTable = m.Groups[2].Value.Trim();
            }
            else if (m.Groups[3].Success)
            {
                verb = "SELECT";
                rawTable = m.Groups[3].Value.Trim();
            }
            else
            {
                continue;
            }

            var matchedTable = AllowedTables.FirstOrDefault(t =>
                string.Equals(t, rawTable, StringComparison.OrdinalIgnoreCase)) ?? "OTHER_TABLE";

            tokens.Add($"{verb}:{matchedTable}");
        }

        return tokens.Count > 0 ? string.Join(";", tokens) : "NON_DML";
    }

    private static string FormatExceptionTreeSafe(Exception? root)
    {
        if (root == null)
        {
            return "NULL_EXCEPTION";
        }

        var sb = new StringBuilder();
        var visited = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<(Exception Ex, int Depth, int ParentIndex)>();
        queue.Enqueue((root, 0, -1));

        int nodeCount = 0;
        const int maxNodes = 8;
        const int maxFrames = 32;

        while (queue.Count > 0)
        {
            if (nodeCount >= maxNodes)
            {
                if (sb.Length > 0)
                {
                    sb.Append(" | ");
                }

                sb.Append("TRUNCATED_MAX_NODES");
                break;
            }

            var (current, depth, parentIndex) = queue.Dequeue();
            int currentIndex = nodeCount++;

            if (!visited.Add(current))
            {
                if (sb.Length > 0)
                {
                    sb.Append(" | ");
                }

                sb.Append(CultureInfo.InvariantCulture, $"Node={currentIndex} Depth={depth} Parent={parentIndex} CYCLE_DETECTED");
                continue;
            }

            var sqlNum = current is Microsoft.Data.SqlClient.SqlException sqlEx
                ? sqlEx.Number.ToString(CultureInfo.InvariantCulture)
                : "NONE";

            var st = new StackTrace(current, false);
            var frames = st.GetFrames();
            string framesStr;
            if (frames == null || frames.Length == 0)
            {
                framesStr = "absent";
            }
            else
            {
                var frameList = new List<string>(Math.Min(frames.Length, maxFrames));
                int frameLimit = Math.Min(frames.Length, maxFrames);
                for (int i = 0; i < frameLimit; i++)
                {
                    var m = frames[i].GetMethod();
                    var dt = m?.DeclaringType?.FullName ?? "UNKNOWN_TYPE";
                    var mn = m?.Name ?? "UNKNOWN_METHOD";
                    frameList.Add($"{dt}.{mn}");
                }

                framesStr = string.Join(";", frameList);
                if (frames.Length > maxFrames)
                {
                    framesStr += ";TRUNCATED_FRAMES";
                }
            }

            if (sb.Length > 0)
            {
                sb.Append(" | ");
            }

            sb.Append(CultureInfo.InvariantCulture, $"Node={currentIndex} Depth={depth} Parent={parentIndex} Type={current.GetType().FullName} SqlNum={sqlNum} Frames=[{framesStr}]");

            if (current is AggregateException agg)
            {
                foreach (var inner in agg.InnerExceptions)
                {
                    if (inner != null)
                    {
                        queue.Enqueue((inner, depth + 1, currentIndex));
                    }
                }
            }
            else if (current.InnerException != null)
            {
                queue.Enqueue((current.InnerException, depth + 1, currentIndex));
            }
        }

        return sb.ToString();
    }

    private sealed class DiagnosticDmlInterceptor : DbCommandInterceptor
    {
        public readonly ConcurrentQueue<string> Messages = new();

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            LogCommandSubmitted(command, eventData);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            LogCommandSubmitted(command, eventData);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override DbDataReader ReaderExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result)
        {
            LogCommandExecuted(command, eventData);
            return base.ReaderExecuted(command, eventData, result);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            LogCommandExecuted(command, eventData);
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            LogCommandSubmitted(command, eventData);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            LogCommandSubmitted(command, eventData);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override int NonQueryExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result)
        {
            LogCommandExecuted(command, eventData);
            return base.NonQueryExecuted(command, eventData, result);
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            LogCommandExecuted(command, eventData);
            return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
        {
            LogFailure(command, eventData);
            base.CommandFailed(command, eventData);
        }

        public override Task CommandFailedAsync(
            DbCommand command,
            CommandErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            LogFailure(command, eventData);
            return base.CommandFailedAsync(command, eventData, cancellationToken);
        }

        private void LogFailure(DbCommand command, CommandErrorEventData eventData)
        {
            var sqlEx = eventData.Exception as Microsoft.Data.SqlClient.SqlException
                ?? eventData.Exception.InnerException as Microsoft.Data.SqlClient.SqlException;
            var matchedConstraint = AllowedConstraints.FirstOrDefault(c =>
                sqlEx != null && sqlEx.Message.Contains(c, StringComparison.OrdinalIgnoreCase)) ?? "NONE";
            var batch = ParseBatchStatements(command.CommandText);
            var ctxId = eventData.Context?.ContextId.InstanceId.ToString() ?? "NO_CTX";
            var hasTx = command.Transaction != null;

            Messages.Enqueue($"[DIAG_FAIL] Ex={eventData.Exception.GetType().Name} SqlNum={sqlEx?.Number} Constraint={matchedConstraint} Batch=[{batch}] Tx={hasTx} CtxId={ctxId}");
        }

        private void LogCommandSubmitted(DbCommand command, CommandEventData eventData)
        {
            var batch = ParseBatchStatements(command.CommandText);
            if (batch == "NON_DML" || (batch.StartsWith("SELECT:", StringComparison.Ordinal) && !batch.Contains(';')))
            {
                return;
            }

            var ctxId = eventData.Context?.ContextId.InstanceId.ToString() ?? "NO_CTX";
            var hasTx = command.Transaction != null;
            Messages.Enqueue($"[DIAG_SUBMITTED] Batch=[{batch}] Tx={hasTx} CtxId={ctxId}");
        }

        private void LogCommandExecuted(DbCommand command, CommandExecutedEventData eventData)
        {
            var batch = ParseBatchStatements(command.CommandText);
            if (batch == "NON_DML" || (batch.StartsWith("SELECT:", StringComparison.Ordinal) && !batch.Contains(';')))
            {
                return;
            }

            var ctxId = eventData.Context?.ContextId.InstanceId.ToString() ?? "NO_CTX";
            var hasTx = command.Transaction != null;
            Messages.Enqueue($"[DIAG_EXECUTED] Batch=[{batch}] Tx={hasTx} CtxId={ctxId}");
        }
    }

    private sealed class PrecommitFaultInterceptor(Func<DbContext?, bool> targetFilter)
        : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private readonly ConcurrentDictionary<DbTransaction, int> _writesByTransaction = new();
        private int _executedWritesCount;

        public int ExecutedWritesCount => _executedWritesCount;
        public bool HookReached { get; private set; }
        public Guid CapturedSeasonId { get; private set; }
        public DbTransaction? FaultedTransaction { get; private set; }

        public override DbDataReader ReaderExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result)
        {
            RecordWrite(command, eventData);
            return base.ReaderExecuted(command, eventData, result);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            RecordWrite(command, eventData);
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override int NonQueryExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result)
        {
            RecordWrite(command, eventData);
            return base.NonQueryExecuted(command, eventData, result);
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            RecordWrite(command, eventData);
            return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }

        private void RecordWrite(DbCommand command, CommandExecutedEventData eventData)
        {
            if (eventData.Context is null || !targetFilter(eventData.Context))
            {
                return;
            }

            if (!IsDmlCommand(command))
            {
                return;
            }

            Interlocked.Increment(ref _executedWritesCount);

            if (command.Transaction is not null)
            {
                _writesByTransaction.AddOrUpdate(command.Transaction, 1, (_, count) => count + 1);
            }
        }

        private static bool IsDmlCommand(DbCommand command)
        {
            var text = command.CommandText;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            if (text.TrimStart().StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return text.Contains("INSERT", StringComparison.OrdinalIgnoreCase) ||
                   text.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) ||
                   text.Contains("DELETE", StringComparison.OrdinalIgnoreCase);
        }

        public InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result)
        {
            CheckAndThrow(transaction, eventData.Context);
            return result;
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            CheckAndThrow(transaction, eventData.Context);
            return ValueTask.FromResult(result);
        }

        private void CheckAndThrow(DbTransaction transaction, DbContext? context)
        {
            if (context is not null && targetFilter(context))
            {
                HookReached = true;
                FaultedTransaction = transaction;

                var seasonEntry = context.ChangeTracker.Entries<CropSeason>().FirstOrDefault();
                if (seasonEntry != null)
                {
                    CapturedSeasonId = seasonEntry.Entity.Id;
                }

                if (!_writesByTransaction.IsEmpty && !_writesByTransaction.ContainsKey(transaction))
                {
                    throw new InvalidOperationException("Mismatched transaction between DML execution and TransactionCommitting.");
                }

                throw new InvalidOperationException("Simulated deterministic persistence fault in TransactionCommittingAsync after SQL writes and before transaction commit.");
            }
        }
    }

    private sealed class SeamCoordinatorInterceptor : SaveChangesInterceptor
    {
        public bool SeamReached { get; private set; }
        public Action? OnSavingChanges { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            SeamReached = true;
            OnSavingChanges?.Invoke();
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class PostRollbackMutationInterceptor(
        Func<DbContext?, bool> targetFilter,
        Func<Task> onTransactionRolledBackAsync) : DbTransactionInterceptor
    {
        private int _executed;

        public bool HookExecuted => _executed > 0;

        public override async Task TransactionRolledBackAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not null && targetFilter(eventData.Context))
            {
                if (Interlocked.CompareExchange(ref _executed, 1, 0) == 0)
                {
                    await onTransactionRolledBackAsync();
                }
            }

            await base.TransactionRolledBackAsync(transaction, eventData, cancellationToken);
        }
    }
}
