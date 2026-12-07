using System.Collections.Concurrent;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Transactions;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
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

    #region Crop-Season-Management Parity Gaps (20 cases)

    [Test]
    public async Task IT_CSN_001_Create_TrimmedNameExplicitNullAndOmittedEndDate_PersistsStateAndFullCreateAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envExplicit = await SeedEnvironmentAsync(ownerId, seedSeason: false);
        var (tokOmitted, _, envOmitted) = await CreateOwnedEnvironmentAsync(seedSeason: false);
        var (tokNull, _, envNull) = await CreateOwnedEnvironmentAsync(seedSeason: false);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var cmdExplicit = new CreateCropSeasonCommand(
            MemberOrchardId: envExplicit.OrchardId,
            ZoneId: envExplicit.ZoneId,
            VarietyId: envExplicit.VarietyId,
            CurrentLifecycleStageId: envExplicit.LifecycleStageId,
            BaselineLifecycleId: envExplicit.LifecycleId,
            InitialSeasonalStageId: envExplicit.InitialSeasonalStageId,
            SeasonName: "  Spring Mango Season 2026  ",
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: new DateOnly(2027, 5, 15));

        var respExplicit = await _client.PostAsJsonAsync("/api/crop-seasons", cmdExplicit);
        Assert.That(respExplicit.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdExplicit = (await respExplicit.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(_jsonOptions))!;

        var omittedJson = $$"""
        {
            "memberOrchardId": "{{envOmitted.OrchardId}}",
            "zoneId": "{{envOmitted.ZoneId}}",
            "varietyId": "{{envOmitted.VarietyId}}",
            "currentLifecycleStageId": "{{envOmitted.LifecycleStageId}}",
            "baselineLifecycleId": "{{envOmitted.LifecycleId}}",
            "initialSeasonalStageId": "{{envOmitted.InitialSeasonalStageId}}",
            "seasonName": "  Omitted EndDate Season  ",
            "startDate": "2026-11-15"
        }
        """;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokOmitted);
        var respOmitted = await PostRawJsonAsync(_client, "/api/crop-seasons", omittedJson);
        Assert.That(respOmitted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdOmitted = (await respOmitted.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(_jsonOptions))!;

        var cmdNull = new CreateCropSeasonCommand(
            MemberOrchardId: envNull.OrchardId,
            ZoneId: envNull.ZoneId,
            VarietyId: envNull.VarietyId,
            CurrentLifecycleStageId: envNull.LifecycleStageId,
            BaselineLifecycleId: envNull.LifecycleId,
            InitialSeasonalStageId: envNull.InitialSeasonalStageId,
            SeasonName: "  Explicit Null EndDate Season  ",
            StartDate: new DateOnly(2026, 11, 15),
            EndDate: null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokNull);
        var respNull = await _client.PostAsJsonAsync("/api/crop-seasons", cmdNull);
        Assert.That(respNull.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdNull = (await respNull.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(_jsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbExplicit = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == createdExplicit.Id);
        var dbOmitted = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == createdOmitted.Id);
        var dbNull = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == createdNull.Id);
        var auditsExplicit = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == createdExplicit.Id)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(respExplicit.Headers.Location?.ToString(), Is.EqualTo($"/api/crop-seasons/{createdExplicit.Id}"));
            Assert.That(createdExplicit.Status, Is.EqualTo("Active"));
            Assert.That(createdExplicit.SeasonName, Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(createdExplicit.BaselineLifecycleId, Is.EqualTo(envExplicit.LifecycleId));
            Assert.That(createdExplicit.InitialSeasonalStageId, Is.EqualTo(envExplicit.InitialSeasonalStageId));
            Assert.That(createdExplicit.EndDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
            Assert.That(Convert.FromBase64String(createdExplicit.RowVersion), Is.EqualTo(dbExplicit.RowVersion));
            Assert.That(Convert.FromBase64String(createdExplicit.RowVersion), Has.Length.EqualTo(8));

            Assert.That(createdOmitted.SeasonName, Is.EqualTo("Omitted EndDate Season"));
            Assert.That(createdOmitted.EndDate, Is.Null);
            Assert.That(dbOmitted.EndDate, Is.Null);

            Assert.That(createdNull.SeasonName, Is.EqualTo("Explicit Null EndDate Season"));
            Assert.That(createdNull.EndDate, Is.Null);
            Assert.That(dbNull.EndDate, Is.Null);

            Assert.That(auditsExplicit, Has.Count.EqualTo(1));
            var audit = auditsExplicit[0];
            Assert.That(audit.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(audit.Action, Is.EqualTo("Create"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audit.ChangedAt.Offset, Is.EqualTo(TimeSpan.Zero));
            Assert.That(audit.NewValues, Is.Not.Null.And.Not.Empty);

            using var doc = JsonDocument.Parse(audit.NewValues!);
            Assert.That(doc.RootElement.GetProperty("seasonName").GetString(), Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(doc.RootElement.GetProperty("status").GetString(), Is.EqualTo("Active"));
        });
    }

    [Test]
    public async Task IT_CSN_003_Create_NoActivePlantsInZone_CoversEndedWrongVarietyAndWrongZoneWithZeroWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envEnded = await SeedEnvironmentAsync(ownerId, seedActivePlant: true, endPlant: true, seedSeason: false);
        var (tokWrongVariety, _, envWrongVariety) = await CreateOwnedEnvironmentAsync(seedActivePlant: false, seedSeason: false);
        var (tokWrongZone, _, envWrongZone) = await CreateOwnedEnvironmentAsync(seedActivePlant: false, seedSeason: false);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var today = TimeProvider.System.GetVietnamToday();

            // Active plant of Pomelo (different variety) placed into envWrongVariety.ZoneId
            var posPomelo = PlantPosition.Create(envWrongVariety.RowId, 2, _geometryFactory.CreatePoint(new Coordinate(106.003, 10.003)));
            var pomeloPlant = Plant.Create(posPomelo.Id, envWrongVariety.SecondaryVarietyId, today.AddDays(-5), today).Value;
            db.PlantPositions.Add(posPomelo);
            db.Plants.Add(pomeloPlant);

            // Active Mango plant placed into ZoneSouth (Zone 2) instead of ZoneNorth (Zone 1)
            var rowZone2 = PlantingRow.Create(envWrongZone.SecondaryZoneId, "Row Zone 2",
                _geometryFactory.CreateLineString([new Coordinate(106.021, 10.021), new Coordinate(106.025, 10.025)]));
            var posZone2 = PlantPosition.Create(rowZone2.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.022, 10.022)));
            var plantZone2 = Plant.Create(posZone2.Id, envWrongZone.VarietyId, today.AddDays(-5), today).Value;
            db.PlantingRows.Add(rowZone2);
#if !NAME_KEY_DROP
            db.Entry(rowZone2).Property<string>("RowCode").CurrentValue = $"R2_{Guid.NewGuid():N}"[..9].ToUpperInvariant();
#endif
            db.PlantPositions.Add(posZone2);
            db.Plants.Add(plantZone2);

            await db.SaveChangesAsync();
        }

        Guid[] testedZoneIds = [envEnded.ZoneId, envWrongVariety.ZoneId, envWrongZone.ZoneId];
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respEnded = await PostCreateCropSeasonAsync(envEnded);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokWrongVariety);
        var respWrongVariety = await PostCreateCropSeasonAsync(envWrongVariety);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokWrongZone);
        var respWrongZone = await PostCreateCropSeasonAsync(envWrongZone);

        await AssertProblemDetailsAsync(respEnded, HttpStatusCode.BadRequest, "CropSeason.NoActivePlantsInZone");
        await AssertProblemDetailsAsync(respWrongVariety, HttpStatusCode.BadRequest, "CropSeason.NoActivePlantsInZone");
        await AssertProblemDetailsAsync(respWrongZone, HttpStatusCode.BadRequest, "CropSeason.NoActivePlantsInZone");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seasonsCount = await verifyDb.CropSeasons.CountAsync(s => testedZoneIds.Contains(s.ZoneId));
        Assert.That(seasonsCount, Is.EqualTo(0), "Zero seasons may be persisted when active matching plants are absent.");
    }

    [Test]
    public async Task IT_CSN_004_Create_SequentialDuplicateAndBarrierRace_Returns409AndLeavesSingleWinner()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var envSequential = await SeedEnvironmentAsync(ownerId, seedSeason: false);
        var firstResp = await PostCreateCropSeasonAsync(envSequential, "First Active Season");
        Assert.That(firstResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var firstCreated = (await firstResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(_jsonOptions))!;

        var secondResp = await PostCreateCropSeasonAsync(envSequential, "Sequential Duplicate Season");
        await AssertProblemDetailsAsync(secondResp, HttpStatusCode.Conflict, "CropSeason.ActiveSeasonAlreadyExists");

        using (var seqScope = _factory.Services.CreateScope())
        {
            var seqDb = seqScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seasons = await seqDb.CropSeasons.AsNoTracking()
                .Where(s => s.ZoneId == envSequential.ZoneId && s.VarietyId == envSequential.VarietyId)
                .ToListAsync();
            var audits = await seqDb.ChangeHistories.AsNoTracking()
                .Where(h => h.EntityId == firstCreated.Id)
                .ToListAsync();
            Assert.Multiple(() =>
            {
                Assert.That(seasons, Has.Count.EqualTo(1));
                Assert.That(seasons[0].Id, Is.EqualTo(firstCreated.Id));
                Assert.That(seasons[0].SeasonName, Is.EqualTo("First Active Season"));
                Assert.That(audits, Has.Count.EqualTo(1));
            });
        }

        var (tokRace, _, envRace) = await CreateOwnedEnvironmentAsync(seedSeason: false);
        var barrier = new RequestRaceBarrier();
        using var raceFactory = CreateBarrierFactory(barrier);
        using var client1 = CreateRaceClient(raceFactory, tokRace);
        using var client2 = CreateRaceClient(raceFactory, tokRace);

        var cmd1 = BuildCreateCommand(envRace, "Race Winner A");
        var cmd2 = BuildCreateCommand(envRace, "Race Winner B");
        var results = await Task.WhenAll(
            client1.PostAsJsonAsync("/api/crop-seasons", cmd1),
            client2.PostAsJsonAsync("/api/crop-seasons", cmd2));
        barrier.AssertBothArrived();

        var winnerResp = results.Single(r => r.StatusCode == HttpStatusCode.Created);
        var loserResp = results.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        await AssertProblemDetailsAsync(loserResp, HttpStatusCode.Conflict, "CropSeason.ActiveSeasonAlreadyExists");
        var winner = (await winnerResp.Content.ReadFromJsonAsync<CreateCropSeasonResponseDto>(_jsonOptions))!;

        using var raceVerifyScope = _factory.Services.CreateScope();
        var raceVerifyDb = raceVerifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var activeSeasons = await raceVerifyDb.CropSeasons.AsNoTracking()
            .Where(s => s.ZoneId == envRace.ZoneId && s.VarietyId == envRace.VarietyId)
            .ToListAsync();
        var raceAudits = await raceVerifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == winner.Id)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(activeSeasons, Has.Count.EqualTo(1));
            Assert.That(activeSeasons[0].Id, Is.EqualTo(winner.Id));
            Assert.That(raceAudits, Has.Count.EqualTo(1));
            Assert.That(raceAudits[0].Action, Is.EqualTo("Create"));
        });
    }

    [Test]
    public async Task IT_CSN_005_Create_HierarchyMismatchesAndInvalidDates_Return400ExactErrorCodesAndZeroWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, seedSeason: false);
        var (_, _, otherEnv) = await CreateOwnedEnvironmentAsync(seedSeason: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid pomeloLifecycleId;
        Guid pomeloStageId;
        Guid pomeloSeasonalStageId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pomeloLc = VarietyLifecycle.Create(env.OrchardId, env.SecondaryVarietyId, new DateOnly(2026, 1, 1)).Value;
            var pStage = pomeloLc.AddLifecycleStage(1, "Pomelo Stage").Value;
            var pSeasonal = pStage.AddSeasonalStage(1, "Pomelo Bloom").Value;
            db.VarietyLifecycles.Add(pomeloLc);
            await db.SaveChangesAsync();
            pomeloLifecycleId = pomeloLc.Id;
            pomeloStageId = pStage.Id;
            pomeloSeasonalStageId = pSeasonal.Id;
        }

        // (a) BaselineLifecycle belongs to Pomelo while VarietyId is Mango
        var respVarietyMismatch = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            env.OrchardId, env.ZoneId, env.VarietyId, pomeloStageId, pomeloLifecycleId, pomeloSeasonalStageId,
            "Variety Mismatch", new DateOnly(2026, 11, 15)));

        // (b) CurrentLifecycleStageId belongs to another lifecycle
        var respStageMismatch = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            env.OrchardId, env.ZoneId, env.VarietyId, otherEnv.LifecycleStageId, env.LifecycleId, otherEnv.InitialSeasonalStageId,
            "Lifecycle Stage Mismatch", new DateOnly(2026, 11, 15)));

        // (c) InitialSeasonalStageId belongs to another lifecycle stage
        var respInitialMismatch = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            env.OrchardId, env.ZoneId, env.VarietyId, env.LifecycleStageId, env.LifecycleId, otherEnv.InitialSeasonalStageId,
            "Initial Seasonal Stage Mismatch", new DateOnly(2026, 11, 15)));

        // (d) EndDate < StartDate
        var respInvalidDates = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            env.OrchardId, env.ZoneId, env.VarietyId, env.LifecycleStageId, env.LifecycleId, env.InitialSeasonalStageId,
            "Invalid Dates", new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 14)));

        await AssertProblemDetailsAsync(respVarietyMismatch, HttpStatusCode.BadRequest, "CropSeason.VarietyMismatch");
        await AssertProblemDetailsAsync(respStageMismatch, HttpStatusCode.BadRequest, "CropSeason.LifecycleStageNotFound");
        await AssertProblemDetailsAsync(respInitialMismatch, HttpStatusCode.BadRequest, "CropSeason.InitialSeasonalStageMismatch");
        await AssertProblemDetailsAsync(respInvalidDates, HttpStatusCode.BadRequest, "CropSeason.InvalidDates");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var createdCount = await verifyDb.CropSeasons.CountAsync(s => s.ZoneId == env.ZoneId);
        Assert.That(createdCount, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CSN_006_Create_MasksForeignOrchardAndZone_AndRejectsUndesignatedOrchard()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: false);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: false);
        var absentId = Guid.NewGuid();

        var respForeignOrchard = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            envB.OrchardId, envA.ZoneId, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
            "Foreign Orchard", new DateOnly(2026, 11, 15)));
        var respMissingOrchard = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            absentId, envA.ZoneId, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
            "Missing Orchard", new DateOnly(2026, 11, 15)));

        var respMissingVariety = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            envA.OrchardId, envA.ZoneId, absentId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
            "Missing Variety", new DateOnly(2026, 11, 15)));

        var respForeignZone = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            envA.OrchardId, envB.ZoneId, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
            "Foreign Zone", new DateOnly(2026, 11, 15)));
        var respMissingZone = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            envA.OrchardId, absentId, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
            "Missing Zone", new DateOnly(2026, 11, 15)));

        var respMissingProtocol = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            envA.OrchardId, envA.ZoneId, envA.VarietyId, envA.LifecycleStageId, absentId, envA.InitialSeasonalStageId,
            "Missing Protocol", new DateOnly(2026, 11, 15)));

        await AssertProblemDetailsAsync(respForeignOrchard, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemDetailsAsync(respMissingOrchard, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemDetailsAsync(respMissingVariety, HttpStatusCode.NotFound, "Variety.NotFound");
        await AssertProblemDetailsAsync(respForeignZone, HttpStatusCode.NotFound, "Zone.NotFound");
        await AssertProblemDetailsAsync(respMissingZone, HttpStatusCode.NotFound, "Zone.NotFound");
        await AssertProblemDetailsAsync(respMissingProtocol, HttpStatusCode.NotFound, "VarietyLifecycle.NotFound");

        Guid protocolId;
        Guid stageId;
        Guid seasonalStageId;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var existingProtocol = await seedDb.VarietyLifecycles.SingleAsync(l => l.Id == envA.LifecycleId);
            var timeProvider = seedScope.ServiceProvider.GetRequiredService<TimeProvider>();
            var today = timeProvider.GetVietnamToday();
            var protocol = existingProtocol.CreateNextPublishedVersion(
                existingProtocol.ProtocolName,
                today,
                today,
                ownerAId,
                "Cooperative Representative",
                "Agronomist",
                "CERT-DESIGNATED",
                timeProvider.GetUtcNow(),
                "Designated orchard scope",
                scopeType: ProtocolScopeType.DesignatedOrchards).Value;
            var stage = protocol.AddLifecycleStage(1, "Fruiting").Value;
            var seasonalStage = stage.AddSeasonalStage(1, "Flowering").Value;
            seedDb.VarietyLifecycles.Add(protocol);
            await seedDb.SaveChangesAsync();

            protocolId = protocol.Id;
            stageId = stage.Id;
            seasonalStageId = seasonalStage.Id;
        }

        var respExcludedProtocol = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            envA.OrchardId, envA.ZoneId, envA.VarietyId, stageId, protocolId, seasonalStageId,
            "Orchard Outside Protocol Scope", new DateOnly(2026, 11, 15)));
        await AssertProblemDetailsAsync(respExcludedProtocol, HttpStatusCode.Conflict, "CropSeason.ProtocolScopeExcluded");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var totalSeasons = await db.CropSeasons.CountAsync(s => s.ZoneId == envA.ZoneId || s.ZoneId == envB.ZoneId);
        var hasCreateAudit = await db.ChangeHistories.AnyAsync(h =>
            h.EntityType == "CropSeason" && h.Action == "Create" && h.ChangedBy == ownerAId);
        Assert.Multiple(() =>
        {
            Assert.That(totalSeasons, Is.Zero);
            Assert.That(hasCreateAudit, Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_007_Create_RawJsonValidationAndModelBinding_EnforcesExactErrorsAndPositiveBoundaries()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: false);

        // Omitted / null / empty GUIDs + missing startDate + blank seasonName
        var allNullResp = await PostRawJsonAsync(_client, "/api/crop-seasons", "{}");
        Assert.That(allNullResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var doc = JsonDocument.Parse(await allNullResp.Content.ReadAsStringAsync()))
        {
            var root = doc.RootElement;
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.GetProperty("errors").TryGetProperty("command", out _), Is.False);
            Assert.That(root.GetProperty("errors").TryGetProperty("request", out _), Is.False);
            var items = root.GetProperty("validationErrors").EnumerateArray().ToList();
            for (var i = 0; i < _cropSeasonRequiredGuidFields.Length; i++)
            {
                var field = _cropSeasonRequiredGuidFields[i];
                var code = _cropSeasonRequiredGuidCodes[i];
                Assert.That(items.Any(e =>
                    e.GetProperty("field").GetString() == field &&
                    e.GetProperty("code").GetString() == code), Is.True, $"Missing rule {code} for {field}");
            }

            Assert.That(items.Any(e =>
                e.GetProperty("field").GetString() == "startDate" &&
                e.GetProperty("code").GetString() == "CropSeason.StartDate.Required"), Is.True);
            Assert.That(items.Any(e =>
                e.GetProperty("field").GetString() == "seasonName" &&
                e.GetProperty("code").GetString() == "CropSeason.SeasonName.Required"), Is.True);
        }

        // Empty GUIDs + whitespace / 151-char seasonName
        var emptyGuidsCmd = new CreateCropSeasonCommand(
            Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty,
            new string('A', 151), new DateOnly(2026, 11, 15));
        var respEmptyGuids = await _client.PostAsJsonAsync("/api/crop-seasons", emptyGuidsCmd);
        await AssertValidationProblemAsync(respEmptyGuids, "seasonName", "CropSeason.SeasonName.TooLong");

        var respWhitespaceName = await _client.PostAsJsonAsync("/api/crop-seasons",
            BuildCreateCommand(env, "   "));
        await AssertValidationProblemAsync(respWhitespaceName, "seasonName", "CropSeason.SeasonName.Required");

        // Malformed JSON / empty body / null body
        var respMalformed = await PostRawJsonAsync(_client, "/api/crop-seasons", "{ invalid_json }");
        await AssertValidationProblemAsync(respMalformed, string.Empty, "Common.InvalidJsonFormat");

        var respEmptyBody = await PostRawJsonAsync(_client, "/api/crop-seasons", string.Empty);
        await AssertValidationProblemAsync(respEmptyBody, string.Empty, "Common.InvalidInput");

        var respNullBody = await PostRawJsonAsync(_client, "/api/crop-seasons", "null");
        await AssertValidationProblemAsync(respNullBody, string.Empty, "Common.InvalidInput");

        // Type mismatches: startDate: [] and memberOrchardId: []
        var badStartDateJson = $$"""
        {
            "memberOrchardId": "{{env.OrchardId}}",
            "zoneId": "{{env.ZoneId}}",
            "varietyId": "{{env.VarietyId}}",
            "currentLifecycleStageId": "{{env.LifecycleStageId}}",
            "baselineLifecycleId": "{{env.LifecycleId}}",
            "initialSeasonalStageId": "{{env.InitialSeasonalStageId}}",
            "seasonName": "Bad StartDate Type",
            "startDate": []
        }
        """;
        var respBadStartDate = await PostRawJsonAsync(_client, "/api/crop-seasons", badStartDateJson);
        await AssertModelBindingTypeMismatchAsync(respBadStartDate, "startDate");

        var badOrchardJson = $$"""
        {
            "memberOrchardId": [],
            "zoneId": "{{env.ZoneId}}",
            "varietyId": "{{env.VarietyId}}",
            "currentLifecycleStageId": "{{env.LifecycleStageId}}",
            "baselineLifecycleId": "{{env.LifecycleId}}",
            "initialSeasonalStageId": "{{env.InitialSeasonalStageId}}",
            "seasonName": "Bad Orchard Type",
            "startDate": "2026-11-15"
        }
        """;
        var respBadOrchard = await PostRawJsonAsync(_client, "/api/crop-seasons", badOrchardJson);
        await AssertModelBindingTypeMismatchAsync(respBadOrchard, "memberOrchardId");

        // Verify zero DB writes before positive boundary test
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.CropSeasons.CountAsync(s => s.ZoneId == env.ZoneId), Is.EqualTo(0));
        }

        // Positive boundary control: 150-char SeasonName + EndDate == StartDate
        var boundaryName = new string('B', 150);
        var respPositive = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            env.OrchardId, env.ZoneId, env.VarietyId, env.LifecycleStageId, env.LifecycleId, env.InitialSeasonalStageId,
            boundaryName, new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 15)));
        Assert.That(respPositive.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task IT_CSN_008_ApplyCarePlan_UsesPinnedVersion1WhenVersion2IsScheduled_AndCopiesV1StagesInSql()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var lcV1 = await db.VarietyLifecycles.SingleAsync(l => l.Id == env.LifecycleId);
            var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var today = timeProvider.GetVietnamToday();
            var lcV2 = lcV1.CreateNextPublishedVersion(
                lcV1.ProtocolName,
                today.AddDays(1),
                today,
                ownerId,
                "Cooperative Representative",
                "Agronomist",
                "CERT-V2",
                timeProvider.GetUtcNow(),
                "V2 update").Value;
            Assert.Multiple(() =>
            {
                Assert.That(lcV1.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
                Assert.That(lcV1.IsCurrent, Is.True);
                Assert.That(lcV2.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
                Assert.That(lcV2.IsCurrent, Is.False);
            });

            var lsV2 = lcV2.AddLifecycleStage(1, "V2 Stage").Value;
            lsV2.AddSeasonalStage(1, "V2 Completely Different Stage");
            db.VarietyLifecycles.Add(lcV2);
            await db.SaveChangesAsync();
        }

        var applyReq = new ApplySeasonalCarePlanRequestDto
        {
            RowVersion = env.CropSeasonRowVersion!,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{env.CropSeasonId}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var applied = (await applyResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(_jsonOptions))!;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plan = await verifyDb.SeasonalCarePlans.AsNoTracking().SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
        var copiedStages = await verifyDb.CropSeasonStages.AsNoTracking()
            .Where(s => s.CropSeasonId == env.CropSeasonId)
            .OrderBy(s => s.StageOrder)
            .ToListAsync();

        Guid[] expectedStageIds = [env.InitialSeasonalStageId, env.SecondSeasonalStageId];

        Assert.Multiple(() =>
        {
            Assert.That(applied.LifecycleVersion, Is.EqualTo(1));
            Assert.That(plan.AppliedLifecycleVersion, Is.EqualTo(1));
            Assert.That(copiedStages.Select(s => s.SeasonalStageId).ToArray(),
                Is.EqualTo(expectedStageIds));
            Assert.That(copiedStages.Any(s => s.StageName == "V2 Completely Different Stage"), Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_009_ApplyCarePlan_HappyPathDefaultReviewDateZeroCareTasksAndAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envExplicitEnd = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false,
            startDate: new DateOnly(2026, 11, 15), endDate: new DateOnly(2027, 5, 15));
        var (tokNullEnd, _, envNullEnd) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false,
            startDate: new DateOnly(2026, 11, 15), endDate: null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respExplicit = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envExplicitEnd.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envExplicitEnd.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envExplicitEnd.OneTimeActionId] = new DateOnly(2026, 11, 20) },
                ExpectedReviewDates = null
            });
        Assert.That(respExplicit.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawExplicit = await respExplicit.Content.ReadAsStringAsync();
        var bodyExplicit = JsonSerializer.Deserialize<ApplySeasonalCarePlanResponseDto>(rawExplicit, _jsonOptions)!;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokNullEnd);
        var respNullEnd = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envNullEnd.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envNullEnd.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envNullEnd.OneTimeActionId] = new DateOnly(2026, 11, 20) },
                ExpectedReviewDates = null
            });
        Assert.That(respNullEnd.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyNullEnd = (await respNullEnd.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(_jsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbSeasonExplicit = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == envExplicitEnd.CropSeasonId);
        var stagesExplicit = await db.CropSeasonStages.AsNoTracking()
            .Include(s => s.ExpectedCares)
            .Where(s => s.CropSeasonId == envExplicitEnd.CropSeasonId)
            .OrderBy(s => s.StageOrder)
            .ToListAsync();
        var careTaskCount = await db.CareTasks.CountAsync(t => t.CropSeasonId == envExplicitEnd.CropSeasonId || t.CropSeasonId == envNullEnd.CropSeasonId);
        var auditsExplicit = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == envExplicitEnd.CropSeasonId)
            .ToListAsync();
        var updateAudit = auditsExplicit.Single(h => h.Action == "Update");

        using var jsonDoc = JsonDocument.Parse(rawExplicit);
        var expectedCaresJson = jsonDoc.RootElement.GetProperty("activeStage").GetProperty("expectedCares").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(bodyExplicit.PlanId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(bodyExplicit.AppliedDate, Is.EqualTo(TimeProvider.System.GetVietnamToday()));
            Assert.That(bodyExplicit.Warnings, Is.Empty);
            Assert.That(Convert.FromBase64String(bodyExplicit.RowVersion), Is.EqualTo(dbSeasonExplicit.RowVersion));
            Assert.That(bodyExplicit.RowVersion, Is.Not.EqualTo(envExplicitEnd.CropSeasonRowVersion));

            Assert.That(stagesExplicit, Has.Count.EqualTo(2));
            Assert.That(stagesExplicit[0].StageOrder, Is.EqualTo(1));
            Assert.That(stagesExplicit[0].Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(stagesExplicit[0].StartDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(stagesExplicit[0].Id, Is.Not.EqualTo(envExplicitEnd.InitialSeasonalStageId));
            Assert.That(stagesExplicit[0].ExpectedReviewDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
            Assert.That(stagesExplicit[1].Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(stagesExplicit[1].StartDate, Is.Null);
            Assert.That(stagesExplicit[1].ExpectedCares, Is.Empty);

            Assert.That(bodyExplicit.ActiveStage.ExpectedCares.Single(ec => ec.CareActionId == envExplicitEnd.RecurringActionId).ExpectedDate,
                Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(bodyExplicit.ActiveStage.ExpectedCares.Single(ec => ec.CareActionId == envExplicitEnd.OneTimeActionId).ExpectedDate,
                Is.EqualTo(new DateOnly(2026, 11, 20)));
            Assert.That(expectedCaresJson.All(item => !item.TryGetProperty("status", out _)), Is.True,
                "ExpectedCareDto must omit status property.");

            Assert.That(bodyNullEnd.ActiveStage.ExpectedReviewDate, Is.EqualTo(new DateOnly(2026, 11, 15).AddDays(30)));
            Assert.That(careTaskCount, Is.EqualTo(0), "GBR-50: ApplyCarePlan must never auto-create CareTask rows.");
            Assert.That(updateAudit.ChangedFields, Is.EqualTo("CarePlanId,ActiveCropSeasonStageId,ExpectedCaresCount"));
            Assert.That(updateAudit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_CSN_010_ApplyCarePlan_ZeroActionsWarningAndRecurringOnlyMaps_PersistAccurately()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var envEmpty = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false, includeCareActions: false);
        var (tokRecEmpty, _, envRecurringEmptyMap) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, includeOneTimeAction: false);
        var (tokRecOmitted, _, envRecurringOmitted) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, includeOneTimeAction: false);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respEmpty = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envEmpty.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = envEmpty.CropSeasonRowVersion });
        Assert.That(respEmpty.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyEmpty = (await respEmpty.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(_jsonOptions))!;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokRecEmpty);
        var respRecEmpty = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envRecurringEmptyMap.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envRecurringEmptyMap.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly>(),
                ExpectedReviewDates = new Dictionary<Guid, DateOnly>()
            });
        Assert.That(respRecEmpty.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyRecEmpty = (await respRecEmpty.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(_jsonOptions))!;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokRecOmitted);
        var respRecOmitted = await PostRawJsonAsync(
            _client,
            $"/api/crop-seasons/{envRecurringOmitted.CropSeasonId}/care-plan",
            $$"""{"rowVersion":"{{envRecurringOmitted.CropSeasonRowVersion}}"}""");
        Assert.That(respRecOmitted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyRecOmitted = (await respRecOmitted.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponseDto>(_jsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emptyPlanExists = await db.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == envEmpty.CropSeasonId);
        var emptyStagesCount = await db.CropSeasonStages.CountAsync(s => s.CropSeasonId == envEmpty.CropSeasonId);
        var recOmittedPlanExists = await db.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == envRecurringOmitted.CropSeasonId);

        Assert.Multiple(() =>
        {
            Assert.That(bodyEmpty.ActiveStage.ExpectedCares, Is.Empty);
            Assert.That(bodyEmpty.Warnings, Is.EqualTo(_emptyStageWarnings));
            Assert.That(emptyPlanExists, Is.True);
            Assert.That(emptyStagesCount, Is.EqualTo(2));

            Assert.That(bodyRecEmpty.Warnings, Is.Empty);
            Assert.That(bodyRecEmpty.ActiveStage.ExpectedCares, Has.Count.EqualTo(1));
            Assert.That(bodyRecEmpty.ActiveStage.ExpectedCares[0].ExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 15)));

            Assert.That(bodyRecOmitted.Warnings, Is.Empty);
            Assert.That(bodyRecOmitted.ActiveStage.ExpectedCares, Has.Count.EqualTo(1));
            Assert.That(bodyRecOmitted.ActiveStage.ExpectedCares[0].ExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(recOmittedPlanExists, Is.True);
        });
    }

    [Test]
    public async Task IT_CSN_011_ApplyCarePlan_PartialExpectedReviewDatesAndInclusiveDateBoundaries()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);
        var envPartial = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);
        var (tokStart, _, envStartBoundary) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);
        var (tokEnd, _, envEndBoundary) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);
        var (tokInvalid, _, envInvalid) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);

        // Partial review override (only stage 1 supplied; stage 2 defaults to EndDate)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var overrideReview = new DateOnly(2027, 1, 10);
        var respPartial = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envPartial.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envPartial.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envPartial.OneTimeActionId] = startDate.AddDays(5) },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envPartial.InitialSeasonalStageId] = overrideReview }
            });
        Assert.That(respPartial.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Exact StartDate inclusive boundary
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokStart);
        var respStart = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envStartBoundary.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envStartBoundary.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envStartBoundary.OneTimeActionId] = startDate },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envStartBoundary.InitialSeasonalStageId] = startDate }
            });
        Assert.That(respStart.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Exact EndDate inclusive boundary
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokEnd);
        var respEnd = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envEndBoundary.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envEndBoundary.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envEndBoundary.OneTimeActionId] = endDate },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envEndBoundary.InitialSeasonalStageId] = endDate }
            });
        Assert.That(respEnd.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Out-of-bounds (< StartDate and > EndDate)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokInvalid);
        var respBefore = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envInvalid.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envInvalid.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envInvalid.OneTimeActionId] = startDate.AddDays(-1) }
            });
        var respAfter = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envInvalid.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envInvalid.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envInvalid.OneTimeActionId] = startDate.AddDays(1) },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envInvalid.InitialSeasonalStageId] = endDate.AddDays(1) }
            });

        await AssertProblemDetailsAsync(respBefore, HttpStatusCode.BadRequest, "CropSeason.InvalidDates");
        await AssertProblemDetailsAsync(respAfter, HttpStatusCode.BadRequest, "CropSeason.InvalidDates");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var partialStages = await db.CropSeasonStages.AsNoTracking()
            .Where(s => s.CropSeasonId == envPartial.CropSeasonId)
            .OrderBy(s => s.StageOrder)
            .ToListAsync();

        var invalidPlansExist = await db.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == envInvalid.CropSeasonId);
        var invalidStagesExist = await db.CropSeasonStages.AnyAsync(s => s.CropSeasonId == envInvalid.CropSeasonId);

        Assert.Multiple(() =>
        {
            Assert.That(partialStages[0].ExpectedReviewDate, Is.EqualTo(overrideReview));
            Assert.That(partialStages[1].ExpectedReviewDate, Is.EqualTo(endDate));
            Assert.That(invalidPlansExist, Is.False);
            Assert.That(invalidStagesExist, Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_012_ApplyCarePlan_RejectsInvalidMapKeysRecurringKeyAndZeroSeasonalStages()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        // (a) Missing OneTime key
        var respMissingOneTime = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly>()
            });

        // (b) Recurring care action ID sent inside oneTimeDates
        var respRecurringInOneTime = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly>
                {
                    [env.RecurringActionId] = new DateOnly(2026, 11, 20),
                    [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
                }
            });

        // (c) Unknown seasonal stage ID inside expectedReviewDates
        var respInvalidReviewStage = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [env.OneTimeActionId] = new DateOnly(2026, 11, 20) },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = new DateOnly(2026, 12, 20) }
            });

        // (d) Season pointing to a CurrentLifecycleStage with 0 SeasonalStages
        var (tokZeroSeasonal, _, envZeroSeasonal) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, includeEmptyLifecycleStage: true);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.CropSeasons
                .Where(s => s.Id == envZeroSeasonal.CropSeasonId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.CurrentLifecycleStageId, envZeroSeasonal.EmptyLifecycleStageId!.Value));
        }

        string zeroSeasonalRv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var s = await db.CropSeasons.AsNoTracking().SingleAsync(x => x.Id == envZeroSeasonal.CropSeasonId);
            zeroSeasonalRv = Convert.ToBase64String(s.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokZeroSeasonal);
        var respZeroSeasonal = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envZeroSeasonal.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = zeroSeasonalRv });

        await AssertProblemDetailsAsync(respMissingOneTime, HttpStatusCode.BadRequest, "CropSeason.OneTimeExpectedDateRequired");
        await AssertProblemDetailsAsync(respRecurringInOneTime, HttpStatusCode.BadRequest, "CropSeason.InvalidCareActionInOneTimeDates");
        await AssertProblemDetailsAsync(respInvalidReviewStage, HttpStatusCode.BadRequest, "CropSeason.InvalidSeasonalStageInExpectedReviewDates");
        await AssertProblemDetailsAsync(respZeroSeasonal, HttpStatusCode.BadRequest, "VarietyLifecycle.SeasonalStagesRequired");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshEnvSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == env.CropSeasonId);
        var plansExist = await verifyDb.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == env.CropSeasonId || p.CropSeasonId == envZeroSeasonal.CropSeasonId);
        var stagesExist = await verifyDb.CropSeasonStages.AnyAsync(s => s.CropSeasonId == env.CropSeasonId || s.CropSeasonId == envZeroSeasonal.CropSeasonId);
        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToBase64String(freshEnvSeason.RowVersion), Is.EqualTo(env.CropSeasonRowVersion));
            Assert.That(plansExist, Is.False);
            Assert.That(stagesExist, Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_013_ApplyCarePlan_EnforcesGuardPrecedenceIncludingUnappliedClosedSeason()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: false);
        var envApplied = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true);
        var (tokClosed, _, envClosedUnapplied) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        string closedMatchingRv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var closedSeason = await db.CropSeasons.Include(s => s.Stages).SingleAsync(s => s.Id == envClosedUnapplied.CropSeasonId);
            var closeResult = closedSeason.CloseSeason(new DateOnly(2026, 12, 1), allTasksFinishedOrCancelled: true);
            Assert.That(closeResult.IsSuccess, Is.True);
            await db.SaveChangesAsync();
            closedMatchingRv = Convert.ToBase64String(closedSeason.RowVersion);
        }

        var staleToken = Convert.ToBase64String(_staleTokenBytes9);

        // (a) Foreign/missing season even with stale token -> 404 CropSeason.NotFound
        var respForeignWithStale = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envB.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = staleToken });
        var respMissingWithStale = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{Guid.NewGuid()}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = staleToken });

        // (b) Owned applied season with stale token -> 409 Common.ConcurrencyConflict (stale preempts already-applied)
        var respAppliedStale = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envApplied.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = staleToken });

        // (c) Owned applied season with fresh post-apply rowVersion -> 409 CropSeason.CarePlanAlreadyApplied
        var respReapply = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envApplied.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = envApplied.CropSeasonRowVersion });

        // (d) Owned unapplied Closed season (CarePlan == null) with matching rowVersion -> 400 CropSeason.SeasonNotActive
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokClosed);
        var respClosed = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envClosedUnapplied.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = closedMatchingRv });

        await AssertProblemDetailsAsync(respForeignWithStale, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respMissingWithStale, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respAppliedStale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemDetailsAsync(respReapply, HttpStatusCode.Conflict, "CropSeason.CarePlanAlreadyApplied");
        await AssertProblemDetailsAsync(respClosed, HttpStatusCode.BadRequest, "CropSeason.SeasonNotActive");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == envClosedUnapplied.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CSN_014_ApplyCarePlan_ValidationAndModelBinding_ContrastsEmptyGuid400WithNonGuid404()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        // Empty GUID route vs non-GUID route
        var respEmptyGuid = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{Guid.Empty}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = env.CropSeasonRowVersion });
        await AssertValidationProblemAsync(respEmptyGuid, "cropSeasonId", "CropSeason.Id.Required");

        var respNotGuid = await _client.PostAsJsonAsync(
            "/api/crop-seasons/not-a-guid/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = env.CropSeasonRowVersion });
        await AssertProblemDetailsAsync(respNotGuid, HttpStatusCode.NotFound, "Common.EndpointNotFound");

        // Omitted / null / whitespace RowVersion -> CropSeason.RowVersion.Required
        var respRvOmitted = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", "{}");
        await AssertValidationProblemAsync(respRvOmitted, "rowVersion", "CropSeason.RowVersion.Required");

        var respRvBlank = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = "   " });
        await AssertValidationProblemAsync(respRvBlank, "rowVersion", "CropSeason.RowVersion.Required");

        // Invalid Base64 and non-8-byte Base64 -> 400 CropSeason.RowVersion.InvalidFormat
        var respBadBase64 = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = "not-base-64" });
        await AssertValidationProblemAsync(respBadBase64, "rowVersion", "CropSeason.RowVersion.InvalidFormat");

        var respShortBase64 = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto { RowVersion = "AAAA" });
        await AssertValidationProblemAsync(respShortBase64, "rowVersion", "CropSeason.RowVersion.InvalidFormat");

        // Malformed / empty / null / type-mismatch JSON
        var respMalformed = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", "{ invalid_json }");
        await AssertValidationProblemAsync(respMalformed, string.Empty, "Common.InvalidJsonFormat");

        var respEmpty = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", string.Empty);
        await AssertValidationProblemAsync(respEmpty, string.Empty, "Common.InvalidInput");

        var respNull = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", "null");
        await AssertValidationProblemAsync(respNull, string.Empty, "Common.InvalidInput");

        var respOneTimeArray = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            $$"""{"rowVersion":"{{env.CropSeasonRowVersion}}","oneTimeDates":[]}""");
        await AssertModelBindingTypeMismatchAsync(respOneTimeArray, "oneTimeDates");

        var respRowVersionArray = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            """{"rowVersion":[]}""");
        await AssertModelBindingTypeMismatchAsync(respRowVersionArray, "rowVersion");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == env.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CSN_016_CreateAndApplyPrecommitFaults_Return500CommonUnexpectedErrorAndEnforceFailClosedUoW()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Precommit fault on POST /api/crop-seasons
        var envCreate = await SeedEnvironmentAsync(ownerId, seedSeason: false);
        _interceptor.ArmNextCommitFault();
        var createResp = await PostCreateCropSeasonAsync(envCreate, "Precommit Fault Create");
        await AssertProblemDetailsAsync(createResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(1));

        // 2. Precommit fault on POST /api/crop-seasons/{id}/care-plan
        var (tokApply, _, envApply) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokApply);
        _interceptor.ArmNextCommitFault();
        var applyResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envApply.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = envApply.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envApply.OneTimeActionId] = new DateOnly(2026, 11, 20) }
            });
        await AssertProblemDetailsAsync(applyResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(2));

        // 3. Verify complete rollback + fail-closed UnitOfWork guards
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var createFaultSeasonCount = await db.CropSeasons.CountAsync(s => s.ZoneId == envCreate.ZoneId);
        var applyFaultSeason = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == envApply.CropSeasonId);
        var applyPlansCount = await db.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == envApply.CropSeasonId);
        var applyStagesCount = await db.CropSeasonStages.CountAsync(s => s.CropSeasonId == envApply.CropSeasonId);
        var applyAudits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == envApply.CropSeasonId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(createFaultSeasonCount, Is.EqualTo(0));
            Assert.That(Convert.ToBase64String(applyFaultSeason.RowVersion), Is.EqualTo(envApply.CropSeasonRowVersion));
            Assert.That(applyPlansCount, Is.EqualTo(0));
            Assert.That(applyStagesCount, Is.EqualTo(0));
            Assert.That(applyAudits.Any(h => h.Action == "Update"), Is.False);
        });

        // Fail-closed UoW invariants (external transaction & ambient TransactionScope)
        var trackedSeason = await db.CropSeasons
            .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
            .SingleAsync(s => s.Id == envApply.CropSeasonId);
        var applyDomainResult = trackedSeason.ApplyCarePlan(
            new DateOnly(2026, 11, 15),
            new Dictionary<Guid, DateOnly> { [envApply.OneTimeActionId] = new DateOnly(2026, 11, 20) });
        Assert.That(applyDomainResult.IsSuccess, Is.True);
        db.SeasonalCarePlans.Add(applyDomainResult.Value);
        await db.CropSeasonStages.AddRangeAsync(trackedSeason.Stages);
        db.Entry(trackedSeason).Property(s => s.SeasonName).IsModified = true;

        await using (var externalTx = await db.Database.BeginTransactionAsync())
        {
            Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
            await externalTx.RollbackAsync();
        }

        // Unsupported root modification rejected
        db.Entry(trackedSeason).Property(s => s.EndDate).CurrentValue = new DateOnly(2027, 6, 1);
        db.Entry(trackedSeason).Property(s => s.EndDate).IsModified = true;
        Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        db.Entry(trackedSeason).Property(s => s.EndDate).IsModified = false;

        // Ambient TransactionScope rejected
        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        }
    }

    [Test]
    public async Task IT_CSN_017_GetById_PreApplyAndPostApply_VerifiesFullStageCareProjectionAndZeroWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        var preResult = await _interceptor.CaptureSqlAsync(() => _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"));
        Assert.That(preResult.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var preDto = (await preResult.Response.Content.ReadFromJsonAsync<CropSeasonDetailDto>(_jsonOptions))!;

        var applyResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequestDto
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [env.OneTimeActionId] = new DateOnly(2026, 11, 20) }
            });
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var postResult = await _interceptor.CaptureSqlAsync(() => _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"));
        Assert.That(postResult.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var postJson = await postResult.Response.Content.ReadAsStringAsync();
        var postDto = JsonSerializer.Deserialize<CropSeasonDetailDto>(postJson, _jsonOptions)!;

        using var postDoc = JsonDocument.Parse(postJson);
        var expectedCaresRaw = postDoc.RootElement.GetProperty("stages")[0].GetProperty("expectedCares").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(preResult.WriteCommands, Is.Empty);
            Assert.That(postResult.WriteCommands, Is.Empty);

            Assert.That(preDto.HasCarePlan, Is.False);
            Assert.That(preDto.Stages, Is.Empty);
            Assert.That(preDto.InitialSeasonalStageId, Is.EqualTo(env.InitialSeasonalStageId));
            Assert.That(Convert.FromBase64String(preDto.RowVersion), Has.Length.EqualTo(8));

            Assert.That(postDto.HasCarePlan, Is.True);
            Assert.That(postDto.Stages, Has.Count.EqualTo(2));
            Assert.That(postDto.Stages[0].StageOrder, Is.EqualTo(1));
            Assert.That(postDto.Stages[0].StageId, Is.Not.EqualTo(env.InitialSeasonalStageId));
            Assert.That(postDto.Stages[0].ExpectedReviewDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
            Assert.That(postDto.Stages[0].ExpectedCares, Has.Count.EqualTo(2));
            Assert.That(expectedCaresRaw.All(ec => !ec.TryGetProperty("status", out _)), Is.True);
            Assert.That(postDto.RowVersion, Is.Not.EqualTo(preDto.RowVersion));
            Assert.That(Convert.FromBase64String(postDto.RowVersion), Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task IT_CSN_018_GetByIdAndGetPaged_ForeignMaskingAndEmptyGuid404VsNonGuid404()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (tokenB, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: false);

        // Foreign owner B
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var respForeignDetail = await _client.GetAsync($"/api/crop-seasons/{envA.CropSeasonId}");
        var respForeignPaged = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}");

        // Owner A querying absent GUID, empty GUID, and non-GUID
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var respAbsentDetail = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}");
        var respAbsentPaged = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={Guid.NewGuid()}");

        var sqlEmptyGuid = await _interceptor.CaptureSqlAsync(() => _client.GetAsync($"/api/crop-seasons/{Guid.Empty}"));
        var respNotGuid = await _client.GetAsync("/api/crop-seasons/not-a-guid");

        await AssertProblemDetailsAsync(respForeignDetail, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respAbsentDetail, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respForeignPaged, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemDetailsAsync(respAbsentPaged, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemDetailsAsync(sqlEmptyGuid.Response, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respNotGuid, HttpStatusCode.NotFound, "Common.EndpointNotFound");
        Assert.That(sqlEmptyGuid.WriteCommands, Is.Empty);
    }

    [Test]
    public async Task IT_CSN_019_GetPaged_FilteringTieBreakNestedMetadataSqlProjectionAndOwnerIsolation()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: false);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: false);

        Guid appliedTieId;
        Guid unappliedTieId;
        Guid olderId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone1 = await db.Zones.SingleAsync(z => z.Id == envA.ZoneId);
            var zone2 = await db.Zones.SingleAsync(z => z.Id == envA.SecondaryZoneId);
            var lcMango = await db.VarietyLifecycles
                .Include(l => l.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == envA.LifecycleId);

            // Seed Pomelo lifecycle + active plant in Zone 2 for filter separation
            var rowZone2 = PlantingRow.Create(zone2.Id, "Row 2",
                _geometryFactory.CreateLineString([new Coordinate(106.021, 10.021), new Coordinate(106.025, 10.025)]));
            var posZone2 = PlantPosition.Create(rowZone2.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.022, 10.022)));
            var today = TimeProvider.System.GetVietnamToday();
            var pomeloPlant = Plant.Create(posZone2.Id, envA.SecondaryVarietyId, today.AddDays(-5), today).Value;
            db.PlantingRows.Add(rowZone2);
#if !NAME_KEY_DROP
            db.Entry(rowZone2).Property<string>("RowCode").CurrentValue = $"R2_{Guid.NewGuid():N}"[..9].ToUpperInvariant();
#endif
            db.PlantPositions.Add(posZone2);
            db.Plants.Add(pomeloPlant);

            var lcPomelo = VarietyLifecycle.Create(envA.OrchardId, envA.SecondaryVarietyId, new DateOnly(2026, 1, 1)).Value;
            var lsPomelo = lcPomelo.AddLifecycleStage(1, "Pomelo Stage").Value;
            var ssPomelo = lsPomelo.AddSeasonalStage(1, "Pomelo Bloom").Value;
            db.VarietyLifecycles.Add(lcPomelo);

            var s1 = CropSeason.Create(zone1.Id, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
                "Tie Applied Mango", new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15), lcMango, zone1).Value;
            s1.ApplyCarePlan(today, new Dictionary<Guid, DateOnly> { [envA.OneTimeActionId] = new DateOnly(2026, 11, 20) });

            var s2 = CropSeason.Create(zone2.Id, envA.SecondaryVarietyId, lsPomelo.Id, lcPomelo.Id, ssPomelo.Id,
                "Tie Unapplied Pomelo", new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15), lcPomelo, zone2).Value;

            var s3 = CropSeason.Create(zone2.Id, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
                "Older Closed Mango", new DateOnly(2026, 11, 1), new DateOnly(2027, 5, 15), lcMango, zone2).Value;
            s3.CloseSeason(new DateOnly(2026, 11, 2), allTasksFinishedOrCancelled: true);

            await db.CropSeasons.AddRangeAsync(s1, s2, s3);
            await db.SaveChangesAsync();

            appliedTieId = s1.Id;
            unappliedTieId = s2.Id;
            olderId = s3.Id;
        }

        // Default paging + SQL capture
        var defaultCapture = await _interceptor.CaptureSqlAsync(() =>
            _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}"));
        Assert.That(defaultCapture.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var defaultRaw = await defaultCapture.Response.Content.ReadAsStringAsync();
        using var defaultDoc = JsonDocument.Parse(defaultRaw);
        var defaultPaged = JsonSerializer.Deserialize<PaginatedList<CropSeasonSummaryDto>>(defaultRaw, _jsonOptions)!;

        // pageSize=2 page 1 and page 2
        var p1Capture = await _interceptor.CaptureSqlAsync(() =>
            _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&pageNumber=1&pageSize=2"));
        var p1Paged = (await p1Capture.Response.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(_jsonOptions))!;
        var p2Resp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&pageNumber=2&pageSize=2");
        var p2Paged = (await p2Resp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(_jsonOptions))!;

        // Filters & overflow page
        var statusClosedResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&status=Closed");
        var statusClosedPaged = (await statusClosedResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(_jsonOptions))!;
        var zone1Resp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&zoneId={envA.ZoneId}");
        var zone1Paged = (await zone1Resp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(_jsonOptions))!;
        var pomeloResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&varietyId={envA.SecondaryVarietyId}");
        var pomeloPaged = (await pomeloResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(_jsonOptions))!;
        var overflowResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&pageNumber=999");
        var overflowPaged = (await overflowResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryDto>>(_jsonOptions))!;

        Guid[] expectedTieOrder = [.. new[] { appliedTieId, unappliedTieId }.OrderBy(id => new SqlGuid(id))];
        Guid[] expectedOlder = [olderId];
        Guid[] expectedApplied = [appliedTieId];
        Guid[] expectedUnapplied = [unappliedTieId];

        Assert.Multiple(() =>
        {
            Assert.That(defaultDoc.RootElement.TryGetProperty("items", out _), Is.True);
            Assert.That(defaultDoc.RootElement.TryGetProperty("metadata", out _), Is.True);
            Assert.That(defaultDoc.RootElement.TryGetProperty("totalCount", out _), Is.False,
                "Pagination metadata must stay nested inside 'metadata', never top-level.");
            Assert.That(defaultPaged.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(defaultPaged.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(defaultPaged.Items.Any(i => i.Id == envB.CropSeasonId), Is.False,
                "Foreign orchard season must be excluded.");
            Assert.That(defaultPaged.Items.Take(2).Select(i => i.Id).ToArray(), Is.EqualTo(expectedTieOrder));
            Assert.That(defaultPaged.Items[2].Id, Is.EqualTo(olderId));
            Assert.That(defaultPaged.Items.Single(i => i.Id == appliedTieId).ActiveStageName, Is.EqualTo("Flowering"));
            Assert.That(defaultPaged.Items.Single(i => i.Id == unappliedTieId).ActiveStageName, Is.Null);

            Assert.That(p1Paged.Items, Has.Count.EqualTo(2));
            Assert.That(p2Paged.Items, Has.Count.EqualTo(1));
            Assert.That(p1Paged.Items.Select(x => x.Id).Intersect(p2Paged.Items.Select(x => x.Id)), Is.Empty);

            Assert.That(statusClosedPaged.Items.Select(x => x.Id).ToArray(), Is.EqualTo(expectedOlder));
            Assert.That(zone1Paged.Items.Select(x => x.Id).ToArray(), Is.EqualTo(expectedApplied));
            Assert.That(pomeloPaged.Items.Select(x => x.Id).ToArray(), Is.EqualTo(expectedUnapplied));

            Assert.That(overflowPaged.Items, Is.Empty);
            Assert.That(overflowPaged.Metadata.TotalCount, Is.EqualTo(3));

            Assert.That(defaultCapture.WriteCommands, Is.Empty);
            Assert.That(p1Capture.WriteCommands, Is.Empty);
            Assert.That(p1Capture.ReadCommands.Any(sql =>
                sql.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("FETCH", StringComparison.OrdinalIgnoreCase)), Is.True);
            Assert.That(p1Capture.ReadCommands.Any(sql => sql.Contains("SELECT *", StringComparison.OrdinalIgnoreCase)), Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_020_GetPaged_ValidationRejectsInvalidParamsAndAcceptsPageSize1And100()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(ownerId, seedSeason: false);

        await AssertValidationProblemAsync(await _client.GetAsync("/api/crop-seasons"),
            "memberOrchardId", "CropSeason.MemberOrchardId.Required");
        await AssertValidationProblemAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={Guid.Empty}"),
            "memberOrchardId", "CropSeason.MemberOrchardId.Required");
        await AssertValidationProblemAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&zoneId={Guid.Empty}"),
            "zoneId", "CropSeason.ZoneId.Required");
        await AssertValidationProblemAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&varietyId={Guid.Empty}"),
            "varietyId", "CropSeason.VarietyId.Required");

        foreach (var badStatus in _cropSeasonInvalidStatusValues)
        {
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&status={badStatus}"),
                "status", "CropSeason.Status.InvalidValue");
        }

        foreach (var badPage in _invalidPageNumbers)
        {
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageNumber={badPage}"),
                "pageNumber", "Common.PageNumber.OutOfRange");
        }

        await AssertValidationProblemAsync(
            await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageNumber={int.MaxValue}&pageSize=10"),
            "pageNumber", "Common.PageNumber.OutOfRange");

        foreach (var badSize in _invalidPageSizes)
        {
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize={badSize}"),
                "pageSize", "Common.PageSize.OutOfRange");
        }

        var respSize1 = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize=1");
        var respSize100 = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize=100");
        Assert.Multiple(() =>
        {
            Assert.That(respSize1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(respSize100.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    [Test]
    public async Task IT_CSN_021_AllFourCropSeasonEndpoints_Reject401And403AdminAndCoopRepWithZeroWrites()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var createCmd = BuildCreateCommand(env);
        var applyReq = new ApplySeasonalCarePlanRequestDto { RowVersion = env.CropSeasonRowVersion };

        // Anonymous + invalid bearer
        string?[] unauthTokens = [null, "not-a-valid-jwt-token"];
        foreach (var tok in unauthTokens)
        {
            _client.DefaultRequestHeaders.Authorization = tok is null ? null : new AuthenticationHeaderValue("Bearer", tok);
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/crop-seasons", createCmd),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/crop-seasons/{env.CropSeasonId}/care-plan", applyReq),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        // Admin & CooperativeRepresentative -> 403 Auth.Forbidden
        string[] forbiddenTokens = [adminToken, coopToken];
        foreach (var tok in forbiddenTokens)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tok);
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/crop-seasons", createCmd),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/crop-seasons/{env.CropSeasonId}/care-plan", applyReq),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == env.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CSN_022_OpenApiDocument_AlignsAllFourCropSeasonOperationsAndSchemas()
    {
        var resp = await _client.GetAsync("/openapi/v1.json");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");
        var schemas = root.GetProperty("components").GetProperty("schemas");

        var opsById = CollectOperationsById(paths);
        var createAuth = typeof(CropSeasonsController).GetMethod(nameof(CropSeasonsController.CreateAsync))!.GetCustomAttribute<AuthorizeAttribute>();
        var applyAuth = typeof(CropSeasonsController).GetMethod(nameof(CropSeasonsController.ApplyCarePlanAsync))!.GetCustomAttribute<AuthorizeAttribute>();

        Assert.Multiple(() =>
        {
            foreach (var opId in _cropSeasonOperations)
            {
                Assert.That(opsById.ContainsKey(opId), Is.True, $"Missing OpenAPI operation {opId}");
                var op = opsById[opId];
                Assert.That(op.TryGetProperty("security", out var sec), Is.True);
                Assert.That(sec.GetArrayLength(), Is.GreaterThan(0));
                AssertErrorResponsesUseProblemJson(op);
            }

            Assert.That(createAuth?.Roles, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(applyAuth?.Roles, Is.EqualTo(Roles.OrchardOwner));

            var createOp = opsById["CropSeasons_Create"];
            Assert.That(createOp.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
                .GetProperty("schema").GetProperty("$ref").GetString(), Is.EqualTo("#/components/schemas/CreateCropSeasonCommand"));
            Assert.That(createOp.GetProperty("responses").TryGetProperty("201", out _), Is.True);

            var applyOp = opsById["CropSeasons_ApplyCarePlan"];
            Assert.That(applyOp.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
                .GetProperty("schema").GetProperty("$ref").GetString(), Is.EqualTo("#/components/schemas/ApplySeasonalCarePlanRequestDto"));
            Assert.That(applyOp.GetProperty("responses").TryGetProperty("200", out _), Is.True);

            var detailSchema = schemas.GetProperty("CropSeasonDetailDto").GetProperty("properties");
            Assert.That(detailSchema.TryGetProperty("initialSeasonalStageId", out _), Is.True);

            var pagedSchema = schemas.GetProperty("PaginatedListOfCropSeasonSummaryDto").GetProperty("properties");
            Assert.That(pagedSchema.TryGetProperty("items", out _), Is.True);
            Assert.That(pagedSchema.TryGetProperty("metadata", out _), Is.True);

            var expectedCareProps = schemas.GetProperty("ExpectedCareDto").GetProperty("properties");
            Assert.That(expectedCareProps.TryGetProperty("status", out _), Is.False,
                "ExpectedCareDto schema must omit status.");
        });
    }

    #endregion

    #region Care-Task-Management Parity Gaps (IT-CTK-001 to IT-CTK-021)

    [Test]
    public async Task IT_CTK_001_GetPaged_ConjunctionAndSingleFiltersDefaultPageSizeSummaryFieldsAndSqlCheck()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var matchDate = new DateOnly(2026, 11, 15);

        Guid secondSeasonId;
        Guid secondStageId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var lc2 = VarietyLifecycle.Create(env.OrchardId, env.SecondaryVarietyId, new DateOnly(2026, 1, 1)).Value;
            var ls2 = lc2.AddLifecycleStage(1, "Other Stage").Value;
            var ss2 = ls2.AddSeasonalStage(1, "Other Seasonal").Value;
            db.VarietyLifecycles.Add(lc2);

            var secondSeason = CropSeason.Create(env.ZoneId, env.SecondaryVarietyId, ls2.Id, lc2.Id, ss2.Id,
                "Second Season", new DateOnly(2026, 11, 1), new DateOnly(2027, 5, 15), lc2, zone).Value;
            secondSeason.ApplyCarePlan(TimeProvider.System.GetVietnamToday());
            db.CropSeasons.Add(secondSeason);

            var finding = Finding.Create(env.OrchardId, matchDate, InspectionScope.Zone, "Leaf curl",
                affectedZoneId: env.ZoneId, affectedZone: zone).Value;
            var corrective = CareTask.CreateCorrective(env.OrchardId, finding.Id, "Apply spray",
                CareTaskTargetScope.Zone, matchDate, finding: finding, targetZoneId: env.ZoneId, targetZone: zone).Value;
            db.Findings.Add(finding);
            db.CareTasks.Add(corrective);

            await db.SaveChangesAsync();
            secondSeasonId = secondSeason.Id;
            secondStageId = secondSeason.Stages.Single().Id;
        }

        var matchedTaskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.Scheduled,
            toolQuantity: 1m, expectedCareId: env.RecurringExpectedCareId);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.InProgress);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Row, matchDate, CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate.AddDays(10), CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.Scheduled,
            cropSeasonId: secondSeasonId, cropSeasonStageId: secondStageId);

        var conjunctionUrl = $"/api/care-tasks?memberOrchardId={env.OrchardId}&status=Scheduled&taskType=RoutineCare" +
                             $"&zoneId={env.ZoneId}&cropSeasonId={env.CropSeasonId}&fromDate=2026-11-14&toDate=2026-11-16";
        var conjCapture = await _interceptor.CaptureSqlAsync(() => _client.GetAsync(conjunctionUrl));
        Assert.That(conjCapture.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var conjPaged = (await conjCapture.Response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;

        // Single-dimension filters + default PageSize = 10 check
        var defaultResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}");
        var defaultPaged = (await defaultResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;
        var statusOnlyResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&status=InProgress");
        var statusOnlyPaged = (await statusOnlyResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;
        var typeOnlyResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&taskType=Corrective");
        var typeOnlyPaged = (await typeOnlyResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(conjPaged.Items, Has.Count.EqualTo(1));
            var item = conjPaged.Items[0];
            Assert.That(item.Id, Is.EqualTo(matchedTaskId));
            Assert.That(item.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(item.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(item.ExecutionDate, Is.EqualTo(matchDate));
            Assert.That(item.CropSeasonName, Is.Not.Null.And.Not.Empty);
            Assert.That(item.CropSeasonStageName, Is.EqualTo("Flowering"));
            Assert.That(item.TargetDescription, Is.Not.Null.And.Not.Empty);
            Assert.That(item.PlannedResourceCount, Is.EqualTo(1));
            Assert.That(Convert.FromBase64String(item.RowVersion), Has.Length.EqualTo(8));

            Assert.That(conjCapture.WriteCommands, Is.Empty);
            Assert.That(conjCapture.ReadCommands.Any(sql => sql.Contains("SELECT *", StringComparison.OrdinalIgnoreCase)), Is.False);

            Assert.That(defaultPaged.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(statusOnlyPaged.Items.All(i => i.Status == CareTaskStatus.InProgress), Is.True);
            Assert.That(statusOnlyPaged.Items, Has.Count.EqualTo(1));
            Assert.That(typeOnlyPaged.Items.All(i => i.TaskType == CareTaskType.Corrective), Is.True);
            Assert.That(typeOnlyPaged.Items, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_CTK_003_IsOverdue_ComputedAcrossStatusesIsOverdueOnlyFalseAndGetById()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();

        var pastScheduledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Scheduled);
        var pastInProgressId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.InProgress);
        var todayScheduledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today, CareTaskStatus.Scheduled);
        var pastCompletedId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Completed);
        var pastVerifiedId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Verified);
        var pastCancelledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Cancelled);

        var onlyTrueResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        var onlyTrue = (await onlyTrueResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;

        var onlyFalseResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=false");
        var onlyFalse = (await onlyFalseResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;

        Guid[] allIds = [pastScheduledId, pastInProgressId, todayScheduledId, pastCompletedId, pastVerifiedId, pastCancelledId];
        var detailById = new Dictionary<Guid, CareTaskDetailDto>();
        foreach (var id in allIds)
        {
            var resp = await _client.GetAsync($"/api/care-tasks/{id}");
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            detailById[id] = (await resp.Content.ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;
        }

        Guid[] expectedOverdueIds = [pastScheduledId, pastInProgressId];

        Assert.Multiple(() =>
        {
            Assert.That(onlyTrue.Items.Select(t => t.Id).ToArray(),
                Is.EquivalentTo(expectedOverdueIds));
            Assert.That(onlyTrue.Items.All(t => t.IsOverdue), Is.True);
            Assert.That(onlyFalse.Items, Has.Count.EqualTo(6));

            Assert.That(detailById[pastScheduledId].IsOverdue, Is.True);
            Assert.That(detailById[pastInProgressId].IsOverdue, Is.True);
            Assert.That(detailById[todayScheduledId].IsOverdue, Is.False);
            Assert.That(detailById[pastCompletedId].IsOverdue, Is.False);
            Assert.That(detailById[pastVerifiedId].IsOverdue, Is.False);
            Assert.That(detailById[pastCancelledId].IsOverdue, Is.False);
        });
    }

    [Test]
    public async Task IT_CTK_004_IsOverdue_FlipsAtExactVietnamMidnightOneSecondStep165959To170000Utc()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 10, 31, 16, 59, 50, TimeSpan.Zero));
        await using var baseFactory = CreateIsolatedClockBaseFactory(clock);
        await using var hostFactory = CreateIsolatedClockHostFactory(baseFactory, clock);
        using var client = hostFactory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(baseFactory, ownerId, seedSeason: true, applyCarePlan: true,
            startDate: new DateOnly(2026, 10, 1), endDate: new DateOnly(2027, 5, 1));
        var taskId = await SeedRoutineTaskAsync(baseFactory, env, CareTaskTargetScope.Zone, new DateOnly(2026, 10, 31));

        // 16:59:59Z -> 23:59:59 UTC+7 on 2026-10-31 => NOT overdue
        clock.SetUtcNow(new DateTimeOffset(2026, 10, 31, 16, 59, 59, TimeSpan.Zero));
        var pagedBefore = (await (await client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}")).Content
            .ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;
        var detailBefore = (await (await client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;

        // +1 second -> 17:00:00Z -> 00:00:00 UTC+7 on 2026-11-01 => OVERDUE
        clock.SetUtcNow(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        var pagedAfter = (await (await client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}")).Content
            .ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;
        var detailAfter = (await (await client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(pagedBefore.Items.Single(t => t.Id == taskId).IsOverdue, Is.False);
            Assert.That(detailBefore.IsOverdue, Is.False);
            Assert.That(pagedAfter.Items.Single(t => t.Id == taskId).IsOverdue, Is.True);
            Assert.That(detailAfter.IsOverdue, Is.True);
        });
    }

    [Test]
    public async Task IT_CTK_005_GetPaged_Enforces401Auth403BothRoles404Masking400ValidationAndZeroWrites()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: false);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: false);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var capture = await _interceptor.CaptureActionSqlAsync(async () =>
        {
            _client.DefaultRequestHeaders.Authorization = null;
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envB.OrchardId}"),
                HttpStatusCode.NotFound, "MemberOrchard.NotFound");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}"),
                HttpStatusCode.NotFound, "MemberOrchard.NotFound");

            await AssertValidationProblemAsync(await _client.GetAsync("/api/care-tasks"),
                "memberOrchardId", "CareTask.MemberOrchardId.Required");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.Empty}"),
                "memberOrchardId", "CareTask.MemberOrchardId.Required");
            await AssertModelBindingTypeMismatchAsync(await _client.GetAsync("/api/care-tasks?memberOrchardId=not-a-guid"),
                "memberOrchardId");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&pageNumber=0"),
                "pageNumber", "CareTask.PageNumber.OutOfRange");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&pageSize=101"),
                "pageSize", "CareTask.PageSize.OutOfRange");
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&fromDate=2026-12-10&toDate=2026-12-01"),
                "fromDate", "CareTask.FromDate.GreaterThanToDate");
            await AssertModelBindingTypeMismatchAsync(
                await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&status=BadValue"),
                "status");
            await AssertModelBindingTypeMismatchAsync(
                await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&taskType=BadType"),
                "taskType");
        });

        Assert.That(capture.WriteCommands, Is.Empty);
    }

    [Test]
    public async Task IT_CTK_006_GetById_HydratesDetailDtoShortageFormulasAndExcludesSensitiveAndSummaryColumns()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Seed pool with ToolSprayer = 3, MaterialFertilizer = 7m
        var env = await SeedEnvironmentAsync(ownerId, toolStock: 3, materialStock: 7m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var now = TimeProvider.System.GetUtcNow();

        // Companion task reserves 5m material so pool Reserved = 10m while target task own Reserved = 5m
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow.AddDays(1), materialQuantity: 5m);

        Guid targetTaskId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var season = await db.CropSeasons.Include(s => s.Zone).Include(s => s.Stages).SingleAsync(s => s.Id == env.CropSeasonId);
            var stage = season.Stages.Single(s => s.Id == env.CropSeasonStageId);
            var expectedCare = await db.ExpectedCares.SingleAsync(ec => ec.Id == env.RecurringExpectedCareId);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            var task = CareTask.CreateRoutine(
                env.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, tomorrow,
                CareTaskExecutionMethod.Worker, season, stage,
                expectedCareId: expectedCare.Id, expectedCare: expectedCare,
                targetZoneId: zone.Id, targetZone: zone,
                workInstructions: "Spray evenly", notes: "Note text", cycleIntervalDays: 14).Value;

            Assert.That(task.AddPlannedResource(tool, 5m, now).IsSuccess, Is.True);
            Assert.That(task.AddPlannedResource(material, 5m, now).IsSuccess, Is.True);
            Assert.That(task.ActivateInvitation($"hash_{Guid.NewGuid():N}", "protected-token-secret").IsSuccess, Is.True);

            var audit = ChangeHistory.Create("CareTask", task.Id, "Create", "Status", null, "{}", null, ownerId, ActorType.User, now, "203.0.113.55");
            db.CareTasks.Add(task);
            db.ChangeHistories.Add(audit);
            await db.SaveChangesAsync();
            targetTaskId = task.Id;
        }

        var resp = await _client.GetAsync($"/api/care-tasks/{targetTaskId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawJson = await resp.Content.ReadAsStringAsync();
        var detail = JsonSerializer.Deserialize<CareTaskDetailDto>(rawJson, _jsonOptions)!;
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        var toolDto = detail.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
        var matDto = detail.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);

        Assert.Multiple(() =>
        {
            Assert.That(detail.MemberOrchardId, Is.EqualTo(env.OrchardId));
            Assert.That(detail.TargetZoneId, Is.EqualTo(env.ZoneId));
            Assert.That(detail.TargetRowId, Is.Null);
            Assert.That(detail.TargetPlantId, Is.Null);
            Assert.That(detail.SpecificPlantIds, Is.Empty);
            Assert.That(detail.CropSeasonId, Is.EqualTo(env.CropSeasonId));
            Assert.That(detail.CropSeasonStageId, Is.EqualTo(env.CropSeasonStageId));
            Assert.That(detail.ExpectedCareId, Is.EqualTo(env.RecurringExpectedCareId));
            Assert.That(detail.FindingId, Is.Null);
            Assert.That(detail.ChosenTreatment, Is.Null);
            Assert.That(detail.WorkInstructions, Is.EqualTo("Spray evenly"));
            Assert.That(detail.Notes, Is.EqualTo("Note text"));
            Assert.That(detail.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(detail.IsOverdue, Is.False);
            Assert.That(Convert.FromBase64String(detail.RowVersion), Has.Length.EqualTo(8));

            Assert.That(toolDto.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(toolDto.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(toolDto.IsShortage, Is.True);
            Assert.That(toolDto.ShortageQuantity, Is.EqualTo(2m));

            Assert.That(matDto.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(matDto.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(matDto.IsShortage, Is.True);
            Assert.That(matDto.ShortageQuantity, Is.EqualTo(3m));

            Assert.That(root.TryGetProperty("invitationTokenHash", out _), Is.False);
            Assert.That(root.TryGetProperty("invitationProtectedToken", out _), Is.False);
            Assert.That(root.TryGetProperty("clientIp", out _), Is.False);
            Assert.That(root.TryGetProperty("assignedWorkers", out _), Is.False);
            Assert.That(root.TryGetProperty("completionPayload", out _), Is.False);
            Assert.That(root.TryGetProperty("cropSeasonName", out _), Is.False);
            Assert.That(root.TryGetProperty("cropSeasonStageName", out _), Is.False);
            Assert.That(root.TryGetProperty("targetDescription", out _), Is.False);
        });
    }

    [Test]
    public async Task IT_CTK_007_GetById_Enforces401Auth403Roles404Masking400EmptyGuidAndNonGuid404()
    {
        var (tokenA, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        var foreignTaskId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, TimeProvider.System.GetVietnamToday().AddDays(1));

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var capture = await _interceptor.CaptureActionSqlAsync(async () =>
        {
            _client.DefaultRequestHeaders.Authorization = null;
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.NotFound, "CareTask.NotFound");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}"),
                HttpStatusCode.NotFound, "CareTask.NotFound");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks/{Guid.Empty}"),
                "id", "CareTask.Id.Required");
            await AssertProblemDetailsAsync(await _client.GetAsync("/api/care-tasks/not-a-guid"),
                HttpStatusCode.NotFound, "Common.EndpointNotFound");
        });

        Assert.That(capture.WriteCommands, Is.Empty);
    }

    [Test]
    public async Task IT_CTK_008_MultiScopeProjectionSameOwnerOrchardIsolationAndOpenApiCareTaskContract()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var primaryEnv = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true, seedSecondPlantInZone: true);
        var foreignEnv = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);

        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var rowTaskId = await SeedRoutineTaskAsync(primaryEnv, CareTaskTargetScope.Row, tomorrow);
        var plantTaskId = await SeedRoutineTaskAsync(primaryEnv, CareTaskTargetScope.Plant, tomorrow);
        var specificTaskId = await SeedRoutineTaskAsync(primaryEnv, CareTaskTargetScope.SpecificPlants, tomorrow);
        var foreignTaskId = await SeedRoutineTaskAsync(foreignEnv, CareTaskTargetScope.Zone, tomorrow);

        var listCapture = await _interceptor.CaptureSqlAsync(() =>
            _client.GetAsync($"/api/care-tasks?memberOrchardId={primaryEnv.OrchardId}&pageSize=50"));
        var listPaged = (await listCapture.Response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryDto>>(_jsonOptions))!;

        var rowDetail = (await (await _client.GetAsync($"/api/care-tasks/{rowTaskId}")).Content.ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;
        var plantDetail = (await (await _client.GetAsync($"/api/care-tasks/{plantTaskId}")).Content.ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;
        var specificDetail = (await (await _client.GetAsync($"/api/care-tasks/{specificTaskId}")).Content.ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;

        var openApiResp = await _client.GetAsync("/openapi/v1.json");
        Assert.That(openApiResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var openApiDoc = JsonDocument.Parse(await openApiResp.Content.ReadAsStringAsync());
        var opsById = CollectOperationsById(openApiDoc.RootElement.GetProperty("paths"));
        var controllerAuth = typeof(CareTasksController).GetCustomAttribute<AuthorizeAttribute>();

        Guid[] expectedPrimaryTaskIds = [rowTaskId, plantTaskId, specificTaskId];
        Guid[] expectedSpecificPlantIds = [primaryEnv.PlantId, primaryEnv.SecondPlantId!.Value];

        Assert.Multiple(() =>
        {
            Assert.That(listCapture.WriteCommands, Is.Empty);
            Assert.That(listPaged.Items.Select(t => t.Id).ToArray(),
                Is.EquivalentTo(expectedPrimaryTaskIds));
            Assert.That(listPaged.Items.Any(t => t.Id == foreignTaskId), Is.False);
            Assert.That(listPaged.Items.All(t => !string.IsNullOrWhiteSpace(t.TargetDescription)), Is.True);

            Assert.That(rowDetail.TargetRowId, Is.EqualTo(primaryEnv.RowId));
            Assert.That(plantDetail.TargetPlantId, Is.EqualTo(primaryEnv.PlantId));
            Assert.That(specificDetail.TargetZoneId, Is.EqualTo(primaryEnv.ZoneId));
            Assert.That(specificDetail.SpecificPlantIds, Is.EquivalentTo(expectedSpecificPlantIds));

            Assert.That(controllerAuth?.Roles, Is.EqualTo(Roles.OrchardOwner));
            foreach (var opId in _careTaskOperations)
            {
                Assert.That(opsById.ContainsKey(opId), Is.True, $"Missing CareTasks operation {opId}");
                var op = opsById[opId];
                Assert.That(op.TryGetProperty("security", out var sec), Is.True);
                Assert.That(sec.GetArrayLength(), Is.GreaterThan(0));
                AssertErrorResponsesUseProblemJson(op);
            }
        });
    }

    [Test]
    public async Task IT_CTK_009_CreateRoutine_PersistsLinkedAndUnlinkedTasksWithCreateChangeHistoryAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, toolStock: 3, materialStock: 7m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        var req = new CreateRoutineCareTaskRequestDto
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
                new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 1m },
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 5m }
            ]
        };

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", req);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await resp.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;

        // Unlinked task variant (ExpectedCareId = null) with untrimmed Notes
        var unlinkedResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        var unlinkedCreated = (await unlinkedResp.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;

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

        var respRow = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Row,
            TargetRowId = envA.RowId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        });
        var respPlant = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Plant,
            TargetPlantId = envA.PlantId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        });
        var respSpecific = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envB.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "Zone.NotFound");

        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Row,
            TargetRowId = envB.RowId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "PlantingRow.NotFound");

        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Plant,
            TargetPlantId = envB.PlantId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "Plant.NotFound");

        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = envA.ZoneId,
            SpecificPlantIds = [envA.PlantId, envB.PlantId],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "Plant.NotFound");

        var specificCreated = (await respSpecific.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = Guid.NewGuid(),
            CropSeasonStageId = envA.CropSeasonStageId
        }), HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = Guid.NewGuid()
        }), HttpStatusCode.NotFound, "CropSeason.StageNotFound");

        // 4. Non-active CropSeasonStage
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = nonActiveStageId
        }), HttpStatusCode.BadRequest, "CareTask.CrossOrchardTarget");

        // 5. Missing/foreign ExpectedCareId
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId,
            ExpectedCareId = Guid.NewGuid()
        }), HttpStatusCode.NotFound, "CropSeason.CareActionNotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 1m }]
        }), HttpStatusCode.NotFound, "InventoryItem.NotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = envA.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = envA.CropSeasonId,
            CropSeasonStageId = envA.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = envB.MaterialItemId, PlannedQuantity = 1m }]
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

        var baselineReq = new CreateRoutineCareTaskRequestDto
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 1.5m }]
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

        await AssertValidationProblemAsync(await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.SpecificPlants,
            TargetZoneId = env.ZoneId,
            SpecificPlantIds = [env.PlantId, env.PlantId],
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId
        }), "specificPlantIds", "CareTask.SpecificPlantIds.DuplicateItem");

        var badCombinedResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0m },
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0.00001m }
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

        var env = await SeedEnvironmentAsync(baseFactory, ownerId, materialStock: 20m, seedSeason: true, applyCarePlan: true,
            startDate: new DateOnly(2026, 10, 1), endDate: new DateOnly(2027, 5, 1));
        var vnToday = new DateOnly(2026, 11, 1);

        var respTrimmed = await client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        var respWhitespace = await client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = vnToday,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            ExpectedCareId = env.OneTimeExpectedCareId,
            Notes = "   ",
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 2m }]
        });

        Assert.That(respTrimmed.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(respWhitespace.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var idTrimmed = (await respTrimmed.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!.Id;
        var idWhitespace = (await respWhitespace.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!.Id;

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

        var env = await SeedEnvironmentAsync(ownerId, materialStock: 6m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        // (a) Linked OneTimeAction (default MaterialFertilizer = 5m) with omitted/null PlannedResources
        var respDefault1 = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        var respDefault2 = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        var respOverrideEmpty = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        var respUnlinked = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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

        var c1 = (await respDefault1.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;
        var c2 = (await respDefault2.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;
        var c3 = (await respOverrideEmpty.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;
        var c4 = (await respUnlinked.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;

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

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plan = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "7 days", "10 days", "Cut-off today", today, newCycleIntervalDays: 10);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "10 days", "25 days", "Future excluded", today.AddDays(1), newCycleIntervalDays: 25);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "10 days", "Text note", "Text only ignored", today, newCycleIntervalDays: null);
            await db.SaveChangesAsync();
        }

        var createResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        var taskId = (await createResp.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!.Id;

        var detailInitial = (await (await _client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;

        // Insert newer structural adjustment = 5 effective today AFTER task creation
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plan = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "10 days", "5 days", "Post-create plan change", today, newCycleIntervalDays: 5);
            await db.SaveChangesAsync();
        }

        var detailAfter = (await (await _client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailDto>(_jsonOptions))!;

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

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respZero = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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
        var respNeg = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plan = await db.SeasonalCarePlans.SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "7", "14", "Tie A", today, newCycleIntervalDays: 14);
            AddAdjustment(db, plan, env.CropSeasonStageId, env.RecurringActionId, "7", "21", "Tie B", today, newCycleIntervalDays: 21);
            await db.SaveChangesAsync();
        }

        var resp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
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

        var lowStockResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources =
            [
                new PlannedResourceInputDto { InventoryItemId = env.ToolItemId, PlannedQuantity = 5m },
                new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 10m }
            ]
        });
        Assert.That(lowStockResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await lowStockResp.Content.ReadFromJsonAsync<CreateCareTaskResponseDto>(_jsonOptions))!;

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
        var faultResp = await _client.PostAsJsonAsync("/api/care-tasks", new CreateRoutineCareTaskRequestDto
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow.AddDays(1),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }]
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

    [Test]
    public async Task IT_CTK_020_UpdateDetails_ReconcilesNullPreserveReplacementDiffEmptyClearAndAudits()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, TimeProvider.System.GetVietnamToday().AddDays(2),
            toolQuantity: 1m, materialQuantity: 3m);

        string rv0;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv0 = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // (a) PlannedResources = null preserves
        var respA = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Step A",
            Notes = "Note A",
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            PlannedResources = null,
            RowVersion = rv0
        });
        Assert.That(respA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rv1 = (await respA.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponseDto>(_jsonOptions))!.RowVersion;

        // (b) Replacement diff drops Tool and raises Material to 4m
        var respB = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Step B",
            Notes = "Note B",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }],
            RowVersion = rv1
        });
        Assert.That(respB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rv2 = (await respB.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponseDto>(_jsonOptions))!.RowVersion;

        using (var midScope = _factory.Services.CreateScope())
        {
            var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var toolMid = await midDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
            var matMid = await midDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
            Assert.That(toolMid.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(matMid.ReservedQuantity, Is.EqualTo(4m));
        }

        // (c) PlannedResources = [] clears all resources
        var respC = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Step C",
            Notes = "Note C",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [],
            RowVersion = rv2
        });
        Assert.That(respC.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rv3 = (await respC.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponseDto>(_jsonOptions))!.RowVersion;

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await afterDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);
        var matAfter = await afterDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var updateAudits = (await afterDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync())
            .Where(h => h.Action == "Update")
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(rv1, Is.Not.EqualTo(rv0));
            Assert.That(rv2, Is.Not.EqualTo(rv1));
            Assert.That(rv3, Is.Not.EqualTo(rv2));
            Assert.That(Convert.FromBase64String(rv3), Has.Length.EqualTo(8));
            Assert.That(dbTask.Resources, Is.Empty);
            Assert.That(matAfter.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(updateAudits, Has.Count.EqualTo(3));
            Assert.That(updateAudits.All(a =>
                a.ChangedFields == "WorkInstructions,Notes,ExecutionMethod,Resources" &&
                a.ChangedBy == ownerId &&
                !string.IsNullOrWhiteSpace(a.ClientIp)), Is.True);
        });
    }

    [Test]
    public async Task IT_CTK_021_UpdateDetails_ConcurrencyRacesSharedPoolAndNonScheduledLocks_Return409()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        var taskAlphaId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        var taskBetaId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        var inProgressId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.InProgress);

        string rvTask;
        string rvAlpha;
        string rvBeta;
        string rvInProgress;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rvTask = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
            rvAlpha = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskAlphaId)).RowVersion);
            rvBeta = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskBetaId)).RowVersion);
            rvInProgress = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == inProgressId)).RowVersion);
        }

        // Both requests reach the transaction before the task's SQL application lock serializes them.
        var sameTaskBarrier = new RequestRaceBarrier();
        using (var raceFactory1 = CreateBarrierFactory(sameTaskBarrier, beforeTransaction: true))
        using (var c1 = CreateRaceClient(raceFactory1, token))
        using (var c2 = CreateRaceClient(raceFactory1, token))
        {
            var r12 = await Task.WhenAll(
                c1.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
                {
                    WorkInstructions = "Winner A",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvTask
                }),
                c2.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
                {
                    WorkInstructions = "Winner B",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvTask
                }));

            sameTaskBarrier.AssertBothArrived();
            Assert.That(r12.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            var loser = r12.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            await AssertProblemDetailsAsync(loser, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        // Sequential stale token reuse
        var staleResp = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Stale",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rvTask
        });
        await AssertProblemDetailsAsync(staleResp, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // Distinct task locks let both transactions read the shared inventory row before either saves.
        var sharedPoolBarrier = new RequestRaceBarrier();
        using (var raceFactory2 = CreateBarrierFactory(sharedPoolBarrier))
        using (var cA = CreateRaceClient(raceFactory2, token))
        using (var cB = CreateRaceClient(raceFactory2, token))
        {
            var poolRaces = await Task.WhenAll(
                cA.PutAsJsonAsync($"/api/care-tasks/{taskAlphaId}/details", new UpdateCareTaskDetailsRequestDto
                {
                    WorkInstructions = "Alpha",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvAlpha,
                    PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }]
                }),
                cB.PutAsJsonAsync($"/api/care-tasks/{taskBetaId}/details", new UpdateCareTaskDetailsRequestDto
                {
                    WorkInstructions = "Beta",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvBeta,
                    PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 6m }]
                }));

            sharedPoolBarrier.AssertBothArrived();
            Assert.That(poolRaces.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            await AssertProblemDetailsAsync(poolRaces.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        // 3. InProgress -> 409 CareTask.DetailsLockedAfterStart
        var lockedResp = await _client.PutAsJsonAsync($"/api/care-tasks/{inProgressId}/details", new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Locked",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rvInProgress
        });
        await AssertProblemDetailsAsync(lockedResp, HttpStatusCode.Conflict, "CareTask.DetailsLockedAfterStart");
    }

    [Test]
    public async Task IT_CTK_022_UpdateDetails_RoleGuards404Masking400ValidationMalformedRowVersionAndTypeMismatch()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);

        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var taskId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow);
        var foreignTaskId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, tomorrow);

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rowVersion = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var validReq = new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = "Auth probe",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rowVersion
        };

        // 401 & 403
        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", validReq),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", validReq),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", validReq),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        // 404 Foreign & absent task; foreign & absent InventoryItemId
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{foreignTaskId}/details", validReq),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/details", validReq),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = envB.MaterialItemId, PlannedQuantity = 1m }],
            RowVersion = rowVersion
        }), HttpStatusCode.NotFound, "InventoryItem.NotFound");
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 1m }],
            RowVersion = rowVersion
        }), HttpStatusCode.NotFound, "InventoryItem.NotFound");

        // 400 Validation: malformed RowVersion, invalid ExecutionMethod, PlannedResources null/empty/zero/duplicate
        await AssertValidationProblemAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = (CareTaskExecutionMethod)999,
            RowVersion = "bad!"
        }), "rowVersion", "CareTask.RowVersion.Invalid");

        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{taskId}/details", $$"""
        {
            "executionMethod": "Personal",
            "plannedResources": [null],
            "rowVersion": "{{rowVersion}}"
        }
        """, HttpMethod.Put), "plannedResources[0]", "CareTask.PlannedResources.ElementRequired");

        await AssertValidationProblemAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = Guid.Empty, PlannedQuantity = 0m }],
            RowVersion = rowVersion
        }), "plannedResources[0]", "CareTask.PlannedResources.ItemIdRequired");

        await AssertValidationProblemAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources =
            [
                new PlannedResourceInputDto { InventoryItemId = envA.MaterialItemId, PlannedQuantity = 1m },
                new PlannedResourceInputDto { InventoryItemId = envA.MaterialItemId, PlannedQuantity = 2m }
            ],
            RowVersion = rowVersion
        }), "plannedResources", "CareTask.PlannedResources.DuplicateItem");

        // Raw JSON model-binding type mismatch: plannedResources: "not-array"
        await AssertModelBindingTypeMismatchAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{taskId}/details", $$"""
        {
            "executionMethod": "Personal",
            "plannedResources": "not-array",
            "rowVersion": "{{rowVersion}}"
        }
        """, HttpMethod.Put), "plannedResources");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        Assert.That(Convert.ToBase64String(dbTask.RowVersion), Is.EqualTo(rowVersion));
    }

    [Test]
    public async Task IT_CTK_023_UpdateNotes_ScheduledEscapedJsonAndInProgressClearWithAuditVerification()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var scheduledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled, notes: "Old");
        var inProgressId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.InProgress, notes: "Keep first");

        string rvScheduled;
        string rvInProgress;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rvScheduled = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == scheduledId)).RowVersion);
            rvInProgress = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == inProgressId)).RowVersion);
        }

        const string escapedNote = "Audit note: \"quoted\" \\ \n line";
        var respSched = await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = $"  {escapedNote}  ", RowVersion = rvScheduled });
        Assert.That(respSched.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dtoSched = (await respSched.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(_jsonOptions))!;

        var respClearNull = await _client.PatchAsJsonAsync($"/api/care-tasks/{inProgressId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = null, RowVersion = rvInProgress });
        Assert.That(respClearNull.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dtoClearNull = (await respClearNull.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(_jsonOptions))!;

        var respRestore = await _client.PatchAsJsonAsync($"/api/care-tasks/{inProgressId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Temp", RowVersion = dtoClearNull.RowVersion });
        var dtoRestore = (await respRestore.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(_jsonOptions))!;

        var respClearWs = await _client.PatchAsJsonAsync($"/api/care-tasks/{inProgressId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "   ", RowVersion = dtoRestore.RowVersion });
        Assert.That(respClearWs.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dtoClearWs = (await respClearWs.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(_jsonOptions))!;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbSched = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == scheduledId);
        var dbInProg = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == inProgressId);
        var schedAudit = (await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == scheduledId).ToListAsync())
            .Single(h => h.Action == "Update" && h.ChangedFields == "Notes");

        Assert.Multiple(() =>
        {
            Assert.That(dtoSched.RowVersion, Is.Not.EqualTo(rvScheduled));
            Assert.That(Convert.FromBase64String(dtoSched.RowVersion), Has.Length.EqualTo(8));
            Assert.That(dbSched.Notes, Is.EqualTo(escapedNote));

            Assert.That(dtoClearNull.Notes, Is.Null);
            Assert.That(dtoClearWs.RowVersion, Is.Not.EqualTo(dtoRestore.RowVersion));
            Assert.That(dbInProg.Notes, Is.Null);

            Assert.That(schedAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(schedAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(schedAudit.ClientIp, Is.Not.Null.And.Not.Empty);
            Assert.That(schedAudit.NewValues, Does.Not.Contain(schedAudit.ClientIp!));
            Assert.That(schedAudit.OldValues, Does.Not.Contain(schedAudit.ClientIp!));

            using var oldDoc = JsonDocument.Parse(schedAudit.OldValues!);
            using var newDoc = JsonDocument.Parse(schedAudit.NewValues!);
            Assert.That(oldDoc.RootElement.GetProperty("Notes").GetString(), Is.EqualTo("Old"));
            Assert.That(newDoc.RootElement.GetProperty("Notes").GetString(), Is.EqualTo(escapedNote));
        });
    }

    [Test]
    public async Task IT_CTK_024_UpdateNotes_BlocksTerminalStatuses409StaleTokensAndForeign404Masking()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);

        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var completedId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Completed, notes: "Keep Comp");
        var verifiedId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Verified, notes: "Keep Ver");
        var cancelledId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Cancelled, notes: "Keep Canc");
        var scheduledId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled, notes: "Keep Sched");
        var foreignId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, tomorrow);

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var rvById = new Dictionary<Guid, string>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [completedId, verifiedId, cancelledId, scheduledId];
            var rows = await db.CareTasks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync();
            foreach (var r in rows)
            {
                rvById[r.Id] = Convert.ToBase64String(r.RowVersion);
            }
        }

        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "x", RowVersion = rvById[scheduledId] }),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "x", RowVersion = rvById[scheduledId] }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "x", RowVersion = rvById[scheduledId] }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{completedId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Blocked", RowVersion = rvById[completedId] }),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{verifiedId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Blocked", RowVersion = rvById[verifiedId] }),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{cancelledId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Blocked", RowVersion = rvById[cancelledId] }),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");

        var staleToken = Convert.ToBase64String(_staleTokenBytes8);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Stale", RowVersion = staleToken }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{foreignId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Mask", RowVersion = staleToken }),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Mask", RowVersion = staleToken }),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        await AssertValidationProblemAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = new string('Z', 1001), RowVersion = rvById[scheduledId] }),
            "notes", "CareTask.Notes.TooLong");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] checkIds = [completedId, verifiedId, cancelledId, scheduledId];
        var refreshed = await verifyDb.CareTasks.AsNoTracking().Where(t => checkIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        Assert.Multiple(() =>
        {
            Assert.That(refreshed[completedId].Notes, Is.EqualTo("Keep Comp"));
            Assert.That(refreshed[verifiedId].Notes, Is.EqualTo("Keep Ver"));
            Assert.That(refreshed[cancelledId].Notes, Is.EqualTo("Keep Canc"));
            Assert.That(refreshed[scheduledId].Notes, Is.EqualTo("Keep Sched"));
        });
    }

    [Test]
    public async Task IT_CTK_025_DetailsAndNotes_EnforceExactTextLengthScaleAndEmptyRowVersionBoundaries()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, TimeProvider.System.GetVietnamToday().AddDays(2));

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // Valid upper & precision boundaries: 2000, 1000, 0.0001m
        var validDetailsResp = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = new string('W', 2000),
            Notes = new string('N', 1000),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0.0001m }],
            RowVersion = rv
        });
        Assert.That(validDetailsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        rv = (await validDetailsResp.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponseDto>(_jsonOptions))!.RowVersion;

        var validNotesResp = await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = new string('M', 1000), RowVersion = rv });
        Assert.That(validNotesResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        rv = (await validNotesResp.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponseDto>(_jsonOptions))!.RowVersion;

        // Invalid over-bounds: 2001, 1001, 0.00001m
        var overResp = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            WorkInstructions = new string('W', 2001),
            Notes = new string('N', 1001),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInputDto { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0.00001m }],
            RowVersion = rv
        });
        Assert.That(overResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var overDoc = JsonDocument.Parse(await overResp.Content.ReadAsStringAsync()))
        {
            var items = overDoc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.Multiple(() =>
            {
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.WorkInstructions.TooLong"), Is.True);
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.Notes.TooLong"), Is.True);
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.PlannedResources.InvalidQuantity"), Is.True);
            });
        }

        // Empty rowVersion = "" emits both Required and Invalid on PUT /details and PATCH /notes
        var emptyRvDetails = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequestDto
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = string.Empty
        });
        var emptyRvNotes = await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/notes",
            new UpdateCareTaskNotesRequestDto { Notes = "Check", RowVersion = string.Empty });

        await AssertRowVersionRequiredAndInvalidAsync(emptyRvDetails);
        await AssertRowVersionRequiredAndInvalidAsync(emptyRvNotes);
    }

    [Test]
    public async Task IT_CTK_026_Reschedule_UpdatesDateOmitsCycleFromJsonPreservesDbCycleAndRecordsAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        var targetDate = today.AddDays(7);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2),
            expectedCareId: env.RecurringExpectedCareId, cycleIntervalDays: 14);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var resp = await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequestDto
        {
            NewExecutionDate = targetDate,
            Reason = "Adjusted for rain",
            RowVersion = rv
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawJson = await resp.Content.ReadAsStringAsync();
        var dto = JsonSerializer.Deserialize<RescheduleCareTaskResponseDto>(rawJson, _jsonOptions)!;
        using var jsonDoc = JsonDocument.Parse(rawJson);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var audit = (await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync())
            .Single(h => h.Action == "Update" && h.ChangedFields == "ExecutionDate");

        Assert.Multiple(() =>
        {
            Assert.That(dto.ExecutionDate, Is.EqualTo(targetDate));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(rv));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(jsonDoc.RootElement.TryGetProperty("cycleIntervalDays", out _), Is.False,
                "Reschedule response JSON must not expose cycleIntervalDays.");

            Assert.That(dbTask.ExecutionDate, Is.EqualTo(targetDate));
            Assert.That(dbTask.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(audit.OldValues, Is.Not.Null.And.Not.Empty);
            using var oldDoc = JsonDocument.Parse(audit.OldValues!);
            Assert.That(oldDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                Is.EqualTo(today.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(audit.Reason, Is.EqualTo("Adjusted for rain"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty);
            using var newDoc = JsonDocument.Parse(audit.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                Is.EqualTo(targetDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        });
    }

    [Test]
    public async Task IT_CTK_027_Reschedule_SameDayVietnamTodayWith500CharReasonSucceedsAnd501CharFails()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        await using var baseFactory = CreateIsolatedClockBaseFactory(clock);
        await using var hostFactory = CreateIsolatedClockHostFactory(baseFactory, clock);
        using var client = hostFactory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(baseFactory, ownerId, seedSeason: true, applyCarePlan: true,
            startDate: new DateOnly(2026, 10, 1), endDate: new DateOnly(2027, 5, 1));
        var taskId = await SeedRoutineTaskAsync(baseFactory, env, CareTaskTargetScope.Zone, new DateOnly(2026, 11, 5));

        string rv;
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var vnToday = new DateOnly(2026, 11, 1);
        var resp500 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequestDto
        {
            NewExecutionDate = vnToday,
            Reason = new string('R', 500),
            RowVersion = rv
        });
        Assert.That(resp500.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rvAfter = (await resp500.Content.ReadFromJsonAsync<RescheduleCareTaskResponseDto>(_jsonOptions))!.RowVersion;

        var resp501 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequestDto
        {
            NewExecutionDate = vnToday,
            Reason = new string('R', 501),
            RowVersion = rvAfter
        });
        await AssertValidationProblemAsync(resp501, "reason", "CareTask.Reason.TooLong");
    }

    [Test]
    public async Task IT_CTK_028_Reschedule_PastNewExecutionDateIncludingVietnamMidnightBoundary_Returns400AndLeavesStateIntact()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 10, 31, 16, 59, 59, TimeSpan.Zero));
        await using var baseFactory = CreateIsolatedClockBaseFactory(clock);
        await using var hostFactory = CreateIsolatedClockHostFactory(baseFactory, clock);
        using var client = hostFactory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(baseFactory, ownerId, seedSeason: true, applyCarePlan: true,
            startDate: new DateOnly(2026, 10, 1), endDate: new DateOnly(2027, 5, 1));
        var taskId = await SeedRoutineTaskAsync(baseFactory, env, CareTaskTargetScope.Zone, new DateOnly(2026, 11, 5));

        string originalRv;
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            originalRv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // At 16:59:59Z (2026-10-31 VN), 2026-10-30 is in the past
        var respPast1 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequestDto
        {
            NewExecutionDate = new DateOnly(2026, 10, 30),
            Reason = "Past",
            RowVersion = originalRv
        });
        await AssertProblemDetailsAsync(respPast1, HttpStatusCode.BadRequest, "CareTask.PastExecutionDateNotAllowed");

        // Advance 1s to 17:00:00Z (2026-11-01 VN) -> 2026-10-31 is now yesterday
        clock.SetUtcNow(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        var respPast2 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequestDto
        {
            NewExecutionDate = new DateOnly(2026, 10, 31),
            Reason = "Now yesterday in VN",
            RowVersion = originalRv
        });
        await AssertProblemDetailsAsync(respPast2, HttpStatusCode.BadRequest, "CareTask.PastExecutionDateNotAllowed");

        using var verifyScope = baseFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(dbTask.ExecutionDate, Is.EqualTo(new DateOnly(2026, 11, 5)));
            Assert.That(Convert.ToBase64String(dbTask.RowVersion), Is.EqualTo(originalRv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_CTK_029_Reschedule_NonScheduled409Foreign404MaskingAndPreservedInventoryAndExpectedCare()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();

        var inProgId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.InProgress);
        var compId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Completed);
        var verId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Verified);
        var cancId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Cancelled);
        var schedWithResourcesId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2),
            CareTaskStatus.Scheduled, toolQuantity: 2m, materialQuantity: 4m,
            expectedCareId: envA.RecurringExpectedCareId, cycleIntervalDays: 14);
        var foreignId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, today.AddDays(2));

        var rvMap = new Dictionary<Guid, string>();
        DateOnly originalExpectedCareDate;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [inProgId, compId, verId, cancId, schedWithResourcesId];
            var rows = await db.CareTasks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync();
            foreach (var r in rows)
            {
                rvMap[r.Id] = Convert.ToBase64String(r.RowVersion);
            }

            originalExpectedCareDate = (await db.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == envA.RecurringExpectedCareId)).ExpectedDate;
        }

        Guid[] nonSchedIds = [inProgId, compId, verId, cancId];
        foreach (var blockedId in nonSchedIds)
        {
            await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{blockedId}/reschedule",
                new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(6), RowVersion = rvMap[blockedId] }),
                HttpStatusCode.Conflict, "CareTask.DetailsLockedAfterStart");
        }

        var dummyRv = Convert.ToBase64String(_dummyTokenBytes);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{foreignId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(6), RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(6), RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        // Rescheduling Scheduled task leaves reserved inventory & ExpectedCare.ExpectedDate intact
        var okResp = await _client.PatchAsJsonAsync($"/api/care-tasks/{schedWithResourcesId}/reschedule",
            new RescheduleCareTaskRequestDto
            {
                NewExecutionDate = today.AddDays(8),
                Reason = "Rain delay",
                RowVersion = rvMap[schedWithResourcesId]
            });
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var toolAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.ToolItemId);
        var matAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.MaterialItemId);
        var ecAfter = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == envA.RecurringExpectedCareId);

        Assert.Multiple(() =>
        {
            Assert.That(toolAfter.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(matAfter.ReservedQuantity, Is.EqualTo(4m));
            Assert.That(ecAfter.ExpectedDate, Is.EqualTo(originalExpectedCareDate));
        });
    }

    [Test]
    public async Task IT_CTK_030_Reschedule_ConcurrencyBarrierStaleTokenValidationBindingAndRoleGuards()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2));

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        string initialRv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            initialRv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // 401 & 403
        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(4), RowVersion = initialRv }),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(4), RowVersion = initialRv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(4), RowVersion = initialRv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        // Race both reschedules before saving.
        var barrier = new RequestRaceBarrier();
        using (var raceFactory = CreateBarrierFactory(barrier))
        using (var c1 = CreateRaceClient(raceFactory, token))
        using (var c2 = CreateRaceClient(raceFactory, token))
        {
            var results = await Task.WhenAll(
                c1.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
                    new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(5), RowVersion = initialRv }),
                c2.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
                    new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(6), RowVersion = initialRv }));

            barrier.AssertBothArrived();
            Assert.That(results.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            await AssertProblemDetailsAsync(results.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Stale token reuse -> 409
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(7), RowVersion = initialRv }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // Empty/malformed rowVersion, default newExecutionDate, type mismatch newExecutionDate: []
        await AssertRowVersionRequiredAndInvalidAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(7), RowVersion = string.Empty }));

        await AssertValidationProblemAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = today.AddDays(7), RowVersion = "bad!" }),
            "rowVersion", "CareTask.RowVersion.Invalid");

        await AssertValidationProblemAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequestDto { NewExecutionDate = default, RowVersion = initialRv }),
            "newExecutionDate", "CareTask.NewExecutionDate.Required");

        await AssertModelBindingTypeMismatchAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{taskId}/reschedule", $$"""
        {
            "newExecutionDate": [],
            "rowVersion": "{{initialRv}}"
        }
        """, HttpMethod.Patch), "newExecutionDate");
    }

    [Test]
    public async Task IT_CTK_031_Cancel_ScheduledWithInvitationAndResources_ReleasesPoolPreservesCycleAndAudits()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled,
            CareTaskExecutionMethod.Worker, toolQuantity: 2m, materialQuantity: 3m,
            expectedCareId: env.RecurringExpectedCareId, cycleIntervalDays: 7, activateInvitation: true);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var resp = await _client.PostAsJsonAsync($"/api/care-tasks/{taskId}/cancel", new CancelCareTaskRequestDto
        {
            CancellationReason = "  Owner cancelled  ",
            RowVersion = rv
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = (await resp.Content.ReadFromJsonAsync<CancelCareTaskResponseDto>(_jsonOptions))!;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);
        var tool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
        var mat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var audit = (await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync())
            .Single(h => h.Action == "Update" && h.ChangedFields == "Status,CancellationReason");

        Assert.Multiple(() =>
        {
            Assert.That(dto.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dto.CancellationReason, Is.EqualTo("Owner cancelled"));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(rv));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));

            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dbTask.CancellationReason, Is.EqualTo("Owner cancelled"));
            Assert.That(dbTask.IsInvitationActive, Is.False);
            Assert.That(dbTask.CycleIntervalDays, Is.EqualTo(7));
            Assert.That(dbTask.Resources.All(r => r.ReservedQuantity == 0m), Is.True);
            Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(0m));

            Assert.That(audit.Reason, Is.EqualTo("Owner cancelled"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public async Task IT_CTK_032_Cancel_InProgressWithInvitationAndMaterial_ReleasesReservesAndPersistsAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, materialStock: 10m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.InProgress,
            CareTaskExecutionMethod.Worker, materialQuantity: 2m, activateInvitation: true);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var resp = await _client.PostAsJsonAsync($"/api/care-tasks/{taskId}/cancel", new CancelCareTaskRequestDto
        {
            CancellationReason = "Stop mid-execution",
            RowVersion = rv
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);
        var mat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dbTask.IsInvitationActive, Is.False);
            Assert.That(dbTask.Resources.Single().ReservedQuantity, Is.EqualTo(0m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(audits.Any(a => a.Action == "Update" && a.ChangedFields == "Status,CancellationReason"), Is.True);
        });
    }

    [Test]
    public async Task IT_CTK_034_Cancel_Terminal409Foreign404MaskingAndMultiResourcePrecommitFaultRollback()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        var compId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Completed);
        var verId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Verified);
        var cancId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Cancelled);
        var multiResTaskId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled,
            toolQuantity: 2m, materialQuantity: 3m);
        var foreignId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, tomorrow);

        var rvMap = new Dictionary<Guid, string>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [compId, verId, cancId, multiResTaskId];
            foreach (var row in await db.CareTasks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync())
            {
                rvMap[row.Id] = Convert.ToBase64String(row.RowVersion);
            }
        }

        Guid[] terminalIds = [compId, verId, cancId];
        foreach (var tid in terminalIds)
        {
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{tid}/cancel",
                new CancelCareTaskRequestDto { CancellationReason = "Blocked", RowVersion = rvMap[tid] }),
                HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
        }

        var dummyRv = Convert.ToBase64String(_dummyTokenBytes);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{foreignId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Mask", RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Mask", RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        // Precommit fault during multi-resource cancel -> full atomic rollback
        _interceptor.ArmNextCommitFault();
        var faultResp = await _client.PostAsJsonAsync($"/api/care-tasks/{multiResTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Fault mid-cancel", RowVersion = rvMap[multiResTaskId] });
        await AssertProblemDetailsAsync(faultResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbMulti = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == multiResTaskId);
        var tool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.ToolItemId);
        var mat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.MaterialItemId);
        var multiAuditsCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == multiResTaskId);
        Assert.Multiple(() =>
        {
            Assert.That(dbMulti.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(dbMulti.Resources.All(r => r.ReservedQuantity > 0m), Is.True);
            Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(multiAuditsCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_CTK_035_Cancel_VsNotesBarrierRaceStaleTokenMalformedTokenRoleGuardsAndExpectedCareUntouched()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, materialStock: 10m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var raceTaskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow,
            materialQuantity: 3m, expectedCareId: env.RecurringExpectedCareId);

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        string rv;
        DateOnly originalEcDate;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == raceTaskId)).RowVersion);
            originalEcDate = (await db.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == env.RecurringExpectedCareId)).ExpectedDate;
        }

        // Auth guards + malformed token
        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Unauth", RowVersion = rv }),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Admin", RowVersion = rv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Coop", RowVersion = rv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await AssertValidationProblemAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Bad rv", RowVersion = "bad!" }),
            "rowVersion", "CareTask.RowVersion.Invalid");

        // Race POST /cancel vs PATCH /notes
        var barrier = new RequestRaceBarrier();
        using (var raceFactory = CreateBarrierFactory(barrier))
        using (var c1 = CreateRaceClient(raceFactory, token))
        using (var c2 = CreateRaceClient(raceFactory, token))
        {
            var results = await Task.WhenAll(
                c1.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
                    new CancelCareTaskRequestDto { CancellationReason = "Cancel wins or loses", RowVersion = rv }),
                c2.PatchAsJsonAsync($"/api/care-tasks/{raceTaskId}/notes",
                    new UpdateCareTaskNotesRequestDto { Notes = "Notes wins or loses", RowVersion = rv }));

            barrier.AssertBothArrived();
            Assert.That(results.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            await AssertProblemDetailsAsync(results.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        // Stale token reuse
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "Stale", RowVersion = rv }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // Linked ExpectedCare remains untouched
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ecAfter = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == env.RecurringExpectedCareId);
        Assert.That(ecAfter.ExpectedDate, Is.EqualTo(originalEcDate));
    }

    [Test]
    public async Task IT_CTK_036_Cancel_Blank500Vs501ReasonZeroResourceSuccessAndMutationErrorContracts()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var zeroResTaskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == zeroResTaskId)).RowVersion);
        }

        // 415 Unsupported Media Type + malformed JSON on Reschedule and Cancel
        using var plainContent1 = new StringContent("raw", Encoding.UTF8, "text/plain");
        using var plainContent2 = new StringContent("raw", Encoding.UTF8, "text/plain");
        await AssertProblemDetailsAsync(await _client.PatchAsync($"/api/care-tasks/{zeroResTaskId}/reschedule", plainContent1),
            HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
        await AssertProblemDetailsAsync(await _client.PostAsync($"/api/care-tasks/{zeroResTaskId}/cancel", plainContent2),
            HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{zeroResTaskId}/reschedule", "{ invalid_json }", HttpMethod.Patch),
            string.Empty, "Common.InvalidJsonFormat");
        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{zeroResTaskId}/cancel", "{ invalid_json }"),
            string.Empty, "Common.InvalidJsonFormat");

        // Blank -> Required, 501 -> TooLong, 500 -> 200 OK
        await AssertValidationProblemAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{zeroResTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = "   ", RowVersion = rv }),
            "cancellationReason", "CareTask.CancellationReason.Required");

        await AssertValidationProblemAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{zeroResTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = new string('C', 501), RowVersion = rv }),
            "cancellationReason", "CareTask.CancellationReason.TooLong");

        var reason500 = new string('C', 500);
        var okResp = await _client.PostAsJsonAsync($"/api/care-tasks/{zeroResTaskId}/cancel",
            new CancelCareTaskRequestDto { CancellationReason = reason500, RowVersion = rv });
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == zeroResTaskId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == zeroResTaskId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dbTask.CancellationReason, Is.EqualTo(reason500));
            Assert.That(dbTask.Resources, Is.Empty);
            Assert.That(audits.Any(a => a.Action == "Update" && a.ChangedFields == "Status,CancellationReason"), Is.True);
        });
    }

    #endregion

    #region Private Helpers & Test Infrastructure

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

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety1.Id, new DateOnly(2026, 1, 1)).Value;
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

        var createResult = CareTask.CreateRoutine(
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
            cycleIntervalDays: cycleIntervalDays);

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

    #endregion
}
