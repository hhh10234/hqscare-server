using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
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
        var createdExplicit = (await respExplicit.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(_jsonOptions))!;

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
        var createdOmitted = (await respOmitted.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(_jsonOptions))!;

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
        var createdNull = (await respNull.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(_jsonOptions))!;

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
        var firstCreated = (await firstResp.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(_jsonOptions))!;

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
        using var raceFactory = CreateBarrierFactory(barrier, beforeTransaction: true);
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
        var winner = (await winnerResp.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(_jsonOptions))!;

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
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var pomeloLc = await BuildDeliveredProtocolAsync(db, _factory, env.SecondaryVarietyId, env.OrchardId, now);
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
        await AssertProblemDetailsAsync(respExcludedProtocol, HttpStatusCode.NotFound, "VarietyLifecycle.NotFound");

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
}
