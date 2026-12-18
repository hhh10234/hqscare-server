using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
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
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class PlantsRegistrationIntegrationTests
{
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
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private async Task<HttpResponseMessage> PostRegisterPlantsAsync(
        Guid orchardId,
        string? token,
        object body) =>
        await PostRegisterPlantsWithClientAsync(_client, orchardId, token, body);

    private static async Task<HttpResponseMessage> PostRegisterPlantsWithClientAsync(
        HttpClient client,
        Guid orchardId,
        string? token,
        object body)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/orchards/{orchardId}/plants/registrations")
        {
            Content = JsonContent.Create(body)
        };

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    private async Task<Guid> SeedEmptyPositionAsync(Guid existingPositionId, int positionCode)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existing = await db.PlantPositions.FirstAsync(p => p.Id == existingPositionId);
        var newPosition = PlantPosition.Create(
            existing.PlantingRowId,
            positionCode,
            new Point(106.16, 10.16) { SRID = 4326 });
        db.PlantPositions.Add(newPosition);
        await db.SaveChangesAsync();
        return newPosition.Id;
    }

    private async Task<(Guid ZoneId, Guid RowId)> GetZoneAndRowIdAsync(Guid positionId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pos = await db.PlantPositions.Include(p => p.PlantingRow).FirstAsync(p => p.Id == positionId);
        return (pos.PlantingRow!.ZoneId, pos.PlantingRowId);
    }

    [Test]
    public async Task RegisterPlants_WhenAnonymous_Returns401()
    {
        var response = await PostRegisterPlantsAsync(Guid.NewGuid(), null, new { mode = "SelectedPositions" });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task RegisterPlants_WhenOrchardNotFound_Returns404()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var missingOrchardId = Guid.NewGuid();

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { Guid.NewGuid() },
            varietyId = Guid.NewGuid(),
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(missingOrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.NotFound"));
    }

    [Test]
    public async Task RegisterPlants_WhenPositionIdsEmpty_Returns400ValidationError()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = Array.Empty<Guid>(),
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.TryGetProperty("validationErrors", out var validationErrors), Is.True);
    }

    [Test]
    public async Task RegisterPlants_WhenSelectedPositionHasActivePlant_AndNotConfirmed_Returns409ConfirmationRequired()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Seed an empty position in the same row
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 999);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId, emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            confirmRemaining = false
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.OccupiedPositionsConfirmationRequired"));
        Assert.That(root.GetProperty("occupiedCount").GetInt32(), Is.EqualTo(1));
        Assert.That(root.GetProperty("remainingEmptyCount").GetInt32(), Is.EqualTo(1));
        Assert.That(root.TryGetProperty("confirmationSnapshotToken", out var tokenProp), Is.True);
        Assert.That(tokenProp.GetString()?.Length, Is.EqualTo(43));
    }

    [Test]
    public async Task RegisterPlants_WhenSelectedPositionNeverUsed_RegistersSuccessfully201()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 998);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("registeredCount").GetInt32(), Is.EqualTo(1));
        Assert.That(root.GetProperty("skippedOccupiedCount").GetInt32(), Is.EqualTo(0));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var registeredPlant = await db.Plants.FirstOrDefaultAsync(p => p.PlantPositionId == emptyPositionId);
        Assert.That(registeredPlant, Is.Not.Null);
        Assert.That(registeredPlant!.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

        var history = await db.ChangeHistories.FirstOrDefaultAsync(h => h.EntityId == registeredPlant.Id);
        Assert.That(history, Is.Not.Null);
        Assert.That(history!.Action, Is.EqualTo("Create"));
        Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
        Assert.That(history.ChangedBy, Is.EqualTo(owner.UserId));
    }

    [Test]
    public async Task RegisterPlants_WhenNonActiveStatusProvided_RegistersWithHistoricalReasonAndStatus201()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 997);
        var today = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = today,
            initialStatus = "Dead",
            statusEffectiveDate = today,
            statusReason = "Fungal infection from nursery",
            notes = "Quarantine row"
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var registeredPlant = await db.Plants.FirstOrDefaultAsync(p => p.PlantPositionId == emptyPositionId);
        Assert.That(registeredPlant, Is.Not.Null);
        Assert.That(registeredPlant!.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
        Assert.That(registeredPlant.StatusReason, Is.EqualTo("Fungal infection from nursery"));

        var history = await db.ChangeHistories.FirstOrDefaultAsync(h => h.EntityId == registeredPlant.Id);
        Assert.That(history, Is.Not.Null);
        Assert.That(history!.Action, Is.EqualTo("Create"));
        Assert.That(history.Reason, Is.EqualTo("Fungal infection from nursery"));
    }

    [Test]
    public async Task RegisterPlants_CooperativeActiveMode_ConcurrentRequests_OneCreatedOneOccupiedConflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 995);

        var barrier = new ConcurrencyBarrierState();

        using var coordinatingFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(d => d.ServiceType == typeof(ISpatialTransactionManager));
                services.Remove(descriptor);
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new SpatialTransactionManager(db);
                    return new CoordinatingSpatialTransactionManager(inner, barrier);
                });
            });
        });

        using var client1 = coordinatingFactory.CreateClient();
        using var client2 = coordinatingFactory.CreateClient();

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var postTask1 = PostRegisterPlantsWithClientAsync(client1, seeded.OrchardId, owner.Token, body);
        var postTask2 = PostRegisterPlantsWithClientAsync(client2, seeded.OrchardId, owner.Token, body);

        var responses = await Task.WhenAll(postTask1, postTask2);
        var statusCodes = responses.Select(r => r.StatusCode).ToList();

        Assert.That(barrier.LoserArrivedWhileWinnerHeldLock, Is.True,
            "Coordination barrier must prove Request 2 arrived at the transaction boundary while Request 1 actively held the exclusive applock.");

        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Contains.Item(HttpStatusCode.Created), "One concurrent request must win and return 201 Created.");
            Assert.That(statusCodes, Contains.Item(HttpStatusCode.Conflict), "The serialized loser request must detect live occupancy and return 409 Conflict.");
        });

        var loserResponse = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
        using var doc = JsonDocument.Parse(await loserResponse.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.AllPositionsOccupied"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plantsOnPosition = await db.Plants.Where(p => p.PlantPositionId == emptyPositionId).ToListAsync();
        Assert.That(plantsOnPosition, Has.Count.EqualTo(1), "Exactly one active plant must be persisted in database.");
    }

    [Test]
    public async Task RegisterPlants_CooperativeNonActiveMode_ConcurrentRequests_OneCreatedOneRequiresReplacementConflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 994);
        var today = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var barrier = new ConcurrencyBarrierState();

        using var coordinatingFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(d => d.ServiceType == typeof(ISpatialTransactionManager));
                services.Remove(descriptor);
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new SpatialTransactionManager(db);
                    return new CoordinatingSpatialTransactionManager(inner, barrier);
                });
            });
        });

        using var client1 = coordinatingFactory.CreateClient();
        using var client2 = coordinatingFactory.CreateClient();

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = today,
            initialStatus = "Dead",
            statusEffectiveDate = today,
            statusReason = "Fungal infection from nursery",
            notes = "Quarantine row"
        };

        var postTask1 = PostRegisterPlantsWithClientAsync(client1, seeded.OrchardId, owner.Token, body);
        var postTask2 = PostRegisterPlantsWithClientAsync(client2, seeded.OrchardId, owner.Token, body);

        var responses = await Task.WhenAll(postTask1, postTask2);
        var statusCodes = responses.Select(r => r.StatusCode).ToList();

        Assert.That(barrier.LoserArrivedWhileWinnerHeldLock, Is.True,
            "Coordination barrier must prove Request 2 arrived at the transaction boundary while Request 1 actively held the exclusive applock.");

        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Contains.Item(HttpStatusCode.Created), "Winner must create historical non-active plant with 201 Created.");
            Assert.That(statusCodes, Contains.Item(HttpStatusCode.Conflict), "Serialized loser must detect historical plant and return 409 PositionRequiresReplacement.");
        });

        var loserResponse = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
        using var doc = JsonDocument.Parse(await loserResponse.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.PositionRequiresReplacement"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plantsOnPosition = await db.Plants.Where(p => p.PlantPositionId == emptyPositionId).ToListAsync();
        Assert.That(plantsOnPosition, Has.Count.EqualTo(1));
        Assert.That(plantsOnPosition[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
    }

    [Test]
    public async Task RegisterPlants_WhenPhysicalUniqueIndexConflict_SequentialDuplicate_MapsToActivePlantAlreadyExistsAtPosition()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Directly attempt to add a second active plant on the same position to test physical unique index seam through IUnitOfWork
        var duplicatePlant = Plant.Create(
            seeded.PositionId,
            seeded.VarietyId,
            PlantSpatialSeeder.VietnamToday(),
            PlantSpatialSeeder.VietnamToday(),
            "Concurrent plant").Value;

        db.Plants.Add(duplicatePlant);

        var result = await uow.SaveChangesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "UnitOfWork must map physical duplicate active plant violation to Result.Failure.");
            Assert.That(result.Error, Is.EqualTo(PlantErrors.ActivePlantAlreadyExistsAtPosition));
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.ActivePlantAlreadyExistsAtPositionCode));
        });
    }

    [Test]
    public async Task RegisterPlants_WhenPhysicalConcurrentInsertOnSamePosition_TwoDbContextWriters_OneWinsOneMapsToActivePlantConflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 992);
        var today = PlantSpatialSeeder.VietnamToday();

        using var scope1 = _factory.Services.CreateScope();
        var db1 = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow1 = scope1.ServiceProvider.GetRequiredService<IUnitOfWork>();

        using var scope2 = _factory.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow2 = scope2.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var plant1 = Plant.Create(emptyPositionId, seeded.VarietyId, today, today, "Concurrent Writer 1").Value;
        var plant2 = Plant.Create(emptyPositionId, seeded.VarietyId, today, today, "Concurrent Writer 2").Value;

        db1.Plants.Add(plant1);
        db2.Plants.Add(plant2);

        var task1 = uow1.SaveChangesAsync();
        var task2 = uow2.SaveChangesAsync();

        var results = await Task.WhenAll(task1, task2);

        Assert.Multiple(() =>
        {
            Assert.That(results.Any(r => r.IsSuccess), Is.True, "One concurrent writer must successfully commit the active plant.");
            Assert.That(results.Any(r => r.IsFailure), Is.True, "The losing concurrent writer must encounter physical unique index conflict.");

            var failure = results.First(r => r.IsFailure);
            Assert.That(failure.Error, Is.EqualTo(PlantErrors.ActivePlantAlreadyExistsAtPosition),
                "Losing writer must have SQL unique constraint violation mapped to PlantErrors.ActivePlantAlreadyExistsAtPosition via UnitOfWork.");
        });
    }

    [Test]
    public async Task RegisterPlants_WhenPhysicalUniqueIndexConflict_NegativeFallback_UnrelatedConstraintAndEntryGuard()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // The unrelated Zone constraint maps to the Zone error for the active schema.
        var existingZone = await db.Zones.FirstAsync(z => z.MemberOrchardId == seeded.OrchardId);
#if !NAME_KEY_DROP
        var duplicateZoneLegacyCode = db.Entry(existingZone).Property<string>("ZoneCode").CurrentValue;
#endif
        var duplicateZone = Zone.Create(
            existingZone.MemberOrchardId,
#if NAME_KEY_DROP
            existingZone.ZoneName.ToUpperInvariant(),
#else
            "Duplicate Zone",
#endif
            new Polygon(new LinearRing([
                new Coordinate(106.0, 10.0),
                new Coordinate(106.01, 10.0),
                new Coordinate(106.01, 10.01),
                new Coordinate(106.0, 10.01),
                new Coordinate(106.0, 10.0)
            ])) { SRID = 4326 });

        db.Zones.Add(duplicateZone);
#if !NAME_KEY_DROP
        db.Entry(duplicateZone).SetLegacyCatalogCode("ZoneCode", duplicateZoneLegacyCode);
#endif

        var zoneResult = await uow.SaveChangesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(zoneResult.IsFailure, Is.True);
            Assert.That(zoneResult.Error, Is.Not.EqualTo(PlantErrors.ActivePlantAlreadyExistsAtPosition));
#if NAME_KEY_DROP
            Assert.That(zoneResult.Error, Is.EqualTo(ZoneErrors.NameAlreadyExists));
#else
            Assert.That(zoneResult.Error, Is.EqualTo(ZoneErrors.ZoneCodeAlreadyExists));
#endif
        });

        // 2. Generic unique constraint fallback: an unmapped unique constraint (duplicate User Email)
        // must fall back to CommonErrors.UniqueConstraintViolation and never map to PlantErrors
        using var scopeGeneric = _factory.Services.CreateScope();
        var dbGeneric = scopeGeneric.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uowGeneric = scopeGeneric.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var existingUser = await dbGeneric.Users.FirstAsync(u => u.Id == owner.UserId);
        var duplicateUser = User.Create(
            $"unique_user_{Guid.NewGuid():N}",
            existingUser.Email, // duplicate email triggers unique index violation on IX_Users_Email
            "PasswordHash123!",
            "Duplicate User",
            null,
            Roles.OrchardOwner);

        dbGeneric.Users.Add(duplicateUser);

        var genericResult = await uowGeneric.SaveChangesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(genericResult.IsFailure, Is.True);
            Assert.That(genericResult.Error, Is.EqualTo(CommonErrors.UniqueConstraintViolation),
                "Unmapped unique constraint must fall back to CommonErrors.UniqueConstraintViolation.");
            Assert.That(genericResult.Error, Is.Not.EqualTo(PlantErrors.ActivePlantAlreadyExistsAtPosition),
                "Generic unique conflict must not be mapped to Plant error.");
        });
    }

    [Test]
    public async Task RegisterPlants_WhenWriteFailsDuringTransaction_RollsBackAtomically_NoOrphanedPlantOrChangeHistory()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Seed two empty positions: target and companion
        var emptyPos1 = await SeedEmptyPositionAsync(seeded.PositionId, 988);
        var emptyPos2 = await SeedEmptyPositionAsync(seeded.PositionId, 987);

        using var scopeBefore = _factory.Services.CreateScope();
        var dbBefore = scopeBefore.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plantCountBefore = await dbBefore.Plants.CountAsync();
        var historyCountBefore = await dbBefore.ChangeHistories.CountAsync();

        var observation = new RollbackObservationState();

        // Custom factory decorating both ISpatialTransactionManager and IPlantRepository
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var txDescriptor = services.Single(d => d.ServiceType == typeof(ISpatialTransactionManager));
                services.Remove(txDescriptor);
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new SpatialTransactionManager(db);
                    return new InstrumentedSpatialTransactionManager(inner, observation);
                });

                var repoDescriptors = services.Where(d => d.ServiceType == typeof(IPlantRepository)).ToList();
                foreach (var descriptor in repoDescriptors)
                {
                    services.Remove(descriptor);
                }
                services.AddScoped<IPlantRepository>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new PlantRepository(db);
                    return new InstrumentedRollbackPlantRepository(inner, db, observation, failAfterAddCount: 2);
                });
            });
        });

        using var coordinatingClient = customFactory.CreateClient();

        // Send a completely valid request for both positions
        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { emptyPos1, emptyPos2 },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsWithClientAsync(coordinatingClient, seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError),
            "Simulated write failure must propagate through production error handling pipeline and return HTTP 500.");

        Assert.Multiple(() =>
        {
            Assert.That(observation.SeamReached, Is.True, "Failure seam must be reached during registration.");
            Assert.That(observation.StagedPlantIds, Has.Count.GreaterThanOrEqualTo(1), "At least one plant must be staged before failure.");
            Assert.That(observation.HasPendingCreateHistoryForStagedPlant, Is.True,
                "ChangeHistory record for the staged plant must be pending in ChangeTracker before failure seam.");
            Assert.That(observation.RollbackInvoked, Is.True, "Spatial transaction scope must have invoked RollbackAsync.");
            Assert.That(observation.CommitInvoked, Is.False, "CommitAsync must never be invoked on failure.");
        });

        // Verify with a fresh context that neither Plant nor ChangeHistory was persisted for either position
        using var scopeAfter = _factory.Services.CreateScope();
        var dbAfter = scopeAfter.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plantCountAfter = await dbAfter.Plants.CountAsync();
        var historyCountAfter = await dbAfter.ChangeHistories.CountAsync();

        var plantsOnCompanionPositions = await dbAfter.Plants
            .Where(p => p.PlantPositionId == emptyPos1 || p.PlantPositionId == emptyPos2)
            .ToListAsync();
        var historiesForStagedPlants = await dbAfter.ChangeHistories
            .Where(h => observation.StagedPlantIds.Contains(h.EntityId))
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(plantCountAfter, Is.EqualTo(plantCountBefore),
                "Atomic rollback must leave no orphaned plants in database.");
            Assert.That(historyCountAfter, Is.EqualTo(historyCountBefore),
                "Atomic rollback must leave no orphaned change histories in database.");
            Assert.That(plantsOnCompanionPositions, Is.Empty,
                "Neither target nor companion position must have any persisted plants.");
            Assert.That(historiesForStagedPlants, Is.Empty,
                "No change history records must exist for staged plant IDs after transaction rollback.");
        });
    }

    [Test]
    public async Task RegisterPlants_AllEmptyMode_WhenValid_RegistersAllEmptySuccessfully201()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 986);
        var (zoneId, rowId) = await GetZoneAndRowIdAsync(seeded.PositionId);

        var body = new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("registeredCount").GetInt32(), Is.GreaterThanOrEqualTo(1));
    }

    [Test]
    public async Task RegisterPlants_AllEmptyMode_WhenAllPositionsOccupied_Returns409BoundedAllPositionsOccupied()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var (zoneId, rowId) = await GetZoneAndRowIdAsync(seeded.PositionId);

        var body = new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.AllPositionsOccupied"));
        Assert.That(root.GetProperty("rowId").GetGuid(), Is.EqualTo(rowId));
        Assert.That(root.GetProperty("occupiedCount").GetInt32(), Is.GreaterThanOrEqualTo(1));
        Assert.That(root.TryGetProperty("occupiedPositionIds", out _), Is.False,
            "AllEmptyInRow must use bounded extension and omit occupiedPositionIds.");
    }

    [Test]
    public async Task RegisterPlants_AllEmptyMode_WhenPositionHasPriorHistory_Returns409PositionRequiresReplacement()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var endedPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 985);
        var (zoneId, rowId) = await GetZoneAndRowIdAsync(seeded.PositionId);

        // Add a historical ended plant to endedPositionId
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var historicalPlant = Plant.CreateHistorical(
                endedPositionId,
                seeded.VarietyId,
                PlantSpatialSeeder.VietnamToday(),
                PlantLifecycleStatus.Ended,
                PlantSpatialSeeder.VietnamToday(),
                PlantSpatialSeeder.VietnamToday(),
                "Ended plant",
                "Historical record").Value;
            db.Plants.Add(historicalPlant);
            await db.SaveChangesAsync();
        }

        var body = new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.PositionRequiresReplacement"));
        Assert.That(root.TryGetProperty("requiresReplacementPositionIds", out var ids), Is.True);
        Assert.That(ids.EnumerateArray().Select(x => x.GetGuid()), Contains.Item(endedPositionId));
    }

    [Test]
    public async Task RegisterPlants_WhenConfirmedRemainingResubmitted_RegistersRemainingPositionsSuccessfully201()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 984);

        var firstBody = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId, emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            confirmRemaining = false
        };

        var firstResponse = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, firstBody);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var doc = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("confirmationSnapshotToken").GetString()!;

        // Resubmit with confirmation
        var confirmBody = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId, emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            confirmRemaining = true,
            confirmationSnapshotToken = token
        };

        var confirmResponse = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, confirmBody);
        Assert.That(confirmResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var confirmDoc = JsonDocument.Parse(await confirmResponse.Content.ReadAsStringAsync());
        var root = confirmDoc.RootElement;
        Assert.That(root.GetProperty("registeredCount").GetInt32(), Is.EqualTo(1));
        Assert.That(root.GetProperty("skippedOccupiedCount").GetInt32(), Is.EqualTo(1));
    }

    [Test]
    public async Task RegisterPlants_WhenStaleConfirmationTokenSubmitted_Returns409StaleConfirmationSnapshot()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPositionId = await SeedEmptyPositionAsync(seeded.PositionId, 983);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId, emptyPositionId },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            confirmRemaining = true,
            confirmationSnapshotToken = "stale_snapshot_token_valid_43_chars_abcdef1"
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.StaleConfirmationSnapshot"));
    }

    [Test]
    public async Task RegisterPlants_WhenUserHasInsufficientRole_Returns403Forbidden()
    {
        var nonOwner = await _client.CreateAndLoginUserAsync(_factory, role: Roles.CooperativeRepresentative);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, nonOwner.UserId);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { Guid.NewGuid() },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, nonOwner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task RegisterPlants_WhenRowBelongsToForeignOrchard_Returns404NotFound()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Seed a second orchard belonging to a different owner to obtain foreign zone and row within owned orchard request
        var foreignOwner = await _client.CreateAndLoginUserAsync(_factory);
        var foreignSeeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, foreignOwner.UserId);
        var (foreignZoneId, foreignRowId) = await GetZoneAndRowIdAsync(foreignSeeded.PositionId);

        var body = new
        {
            mode = "AllEmptyInRow",
            zoneId = foreignZoneId,
            rowId = foreignRowId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        // Post to the owned orchard (seeded.OrchardId) but with foreign zone/row IDs
        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("PlantingRow.NotFound"));
    }

    [Test]
    public async Task RegisterPlants_WhenSelectedPositionsSpanMultipleRowsInSameOrchard_RegistersSuccessfully201()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPos1 = await SeedEmptyPositionAsync(seeded.PositionId, 982);
        var (zoneId, _) = await GetZoneAndRowIdAsync(seeded.PositionId);

        // Seed a second row in the same zone
        Guid emptyPos2;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row2LegacyCode = "ROW-02";
            var row2 = PlantingRow.Create(
                zoneId,
                "Row 2",
                new LineString([new Coordinate(106.16, 10.16), new Coordinate(106.17, 10.17)]) { SRID = 4326 });
            db.PlantingRows.Add(row2);
            db.Entry(row2).SetLegacyCatalogCode("RowCode", row2LegacyCode);
            await db.SaveChangesAsync();

            var pos2 = PlantPosition.Create(
                row2.Id,
                1,
                new Point(106.165, 10.165) { SRID = 4326 });
            db.PlantPositions.Add(pos2);
            await db.SaveChangesAsync();
            emptyPos2 = pos2.Id;
        }

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { emptyPos1, emptyPos2 },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("registeredCount").GetInt32(), Is.EqualTo(2));
    }

    [Test]
    public async Task RegisterPlants_WhenSelectedPositionsExceeds500_Returns400ValidationFailed_WithOutOfRange()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var excessPositions = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray();

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = excessPositions,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(errors.Any(e => e.GetProperty("code").GetString() == "Plant.PositionIds.OutOfRange"), Is.True,
            "Validation errors must contain field code Plant.PositionIds.OutOfRange.");
    }

    [Test]
    public async Task RegisterPlants_WhenAllEmptyInRowCandidatesExceed500_Returns400BatchSizeExceeded()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var (zoneId, rowId) = await GetZoneAndRowIdAsync(seeded.PositionId);

        // Decorate IPlantQueries to simulate candidateCount > 500 for AllEmptyInRow mode
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(d => d.ServiceType == typeof(IPlantQueries));
                services.Remove(descriptor);
                services.AddScoped<IPlantQueries>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new PlantRepository(db);
                    return new BoundedOverflowTestPlantQueries(inner, simulatedCandidateCount: 501);
                });
            });
        });

        using var client = customFactory.CreateClient();

        var body = new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsWithClientAsync(client, seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.BatchSizeExceeded"));
    }

    private sealed class ConcurrencyBarrierState
    {
        private readonly TaskCompletionSource _winnerInsideLock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _loserWaitingForLock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _callCount;

        public bool LoserArrivedWhileWinnerHeldLock { get; set; }

        public int NextCallIndex() => Interlocked.Increment(ref _callCount);

        public void SignalWinnerInsideLock() => _winnerInsideLock.TrySetResult();

        public async Task WaitForWinnerInsideLockAsync(TimeSpan timeout, CancellationToken ct = default)
        {
            var waitTask = _winnerInsideLock.Task;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var completedTask = await Task.WhenAny(waitTask, Task.Delay(timeout, cts.Token));
            if (completedTask != waitTask)
            {
                throw new TimeoutException("Barrier timed out waiting for winner request to acquire lock.");
            }

            await cts.CancelAsync();
        }

        public void SignalLoserArrived()
        {
            LoserArrivedWhileWinnerHeldLock = true;
            _loserWaitingForLock.TrySetResult();
        }

        public async Task WaitForLoserAsync(TimeSpan timeout, CancellationToken ct = default)
        {
            var waitTask = _loserWaitingForLock.Task;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var completedTask = await Task.WhenAny(waitTask, Task.Delay(timeout, cts.Token));
            if (completedTask != waitTask)
            {
                throw new TimeoutException("Barrier timed out waiting for loser request to arrive while winner held lock.");
            }

            await cts.CancelAsync();
        }
    }

    private sealed class CoordinatingSpatialTransactionManager(
        ISpatialTransactionManager inner,
        ConcurrencyBarrierState barrier) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var callIndex = barrier.NextCallIndex();
            if (callIndex == 1)
            {
                var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
                barrier.SignalWinnerInsideLock();
                await barrier.WaitForLoserAsync(TimeSpan.FromSeconds(5), ct);
                return scope;
            }
            else
            {
                await barrier.WaitForWinnerInsideLockAsync(TimeSpan.FromSeconds(5), ct);
                barrier.SignalLoserArrived();
                return await inner.BeginSpatialTransactionAsync(orchardId, ct);
            }
        }
    }

    private sealed class RollbackObservationState
    {
        public bool SeamReached { get; set; }
        public bool RollbackInvoked { get; set; }
        public bool CommitInvoked { get; set; }
        public bool HasPendingCreateHistoryForStagedPlant { get; set; }
        public List<Guid> StagedPlantIds { get; } = [];
    }

    private sealed class InstrumentedSpatialTransactionScope(
        ISpatialTransactionScope inner,
        RollbackObservationState observation) : ISpatialTransactionScope
    {
        public bool IsAcquired => inner.IsAcquired;

        public Task CommitAsync(CancellationToken ct = default)
        {
            observation.CommitInvoked = true;
            return inner.CommitAsync(ct);
        }

        public Task RollbackAsync(CancellationToken ct = default)
        {
            observation.RollbackInvoked = true;
            return inner.RollbackAsync(ct);
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class InstrumentedSpatialTransactionManager(
        ISpatialTransactionManager inner,
        RollbackObservationState observation) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            return new InstrumentedSpatialTransactionScope(scope, observation);
        }
    }

    private sealed class InstrumentedRollbackPlantRepository(
        IPlantRepository inner,
        ApplicationDbContext db,
        RollbackObservationState observation,
        int failAfterAddCount) : IPlantRepository
    {
        public void SetOriginalRowVersion(Plant plant, byte[] rowVersion) => inner.SetOriginalRowVersion(plant, rowVersion);
        public Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default) => inner.GetByIdAsync(id, ct);
        public Task<IReadOnlyList<Plant>> GetByIdsWithHierarchyAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => inner.GetByIdsWithHierarchyAsync(ids, ct);
        public Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.GetActiveByPositionIdAsync(plantPositionId, ct);
        public Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.GetHistoryByPositionIdAsync(plantPositionId, ct);
        public Task<Plant?> GetLatestByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.GetLatestByPositionIdAsync(plantPositionId, ct);
        public Task<bool> HasPlantsOnRowAsync(Guid rowId, CancellationToken ct = default) => inner.HasPlantsOnRowAsync(rowId, ct);
        public Task<bool> HasActivePlantsOnRowAsync(Guid rowId, CancellationToken ct = default) => inner.HasActivePlantsOnRowAsync(rowId, ct);
        public Task<bool> HasAnyPlantByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.HasAnyPlantByPositionIdAsync(plantPositionId, ct);
        public Task<HashSet<Guid>> GetPositionIdsWithPlantsByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.GetPositionIdsWithPlantsByRowIdAsync(rowId, ct);

        public async Task AddAsync(Plant plant, CancellationToken ct = default)
        {
            observation.StagedPlantIds.Add(plant.Id);
            await inner.AddAsync(plant, ct);
            if (observation.StagedPlantIds.Count >= failAfterAddCount)
            {
                var pendingHistories = db.ChangeTracker.Entries<ChangeHistory>()
                    .Select(e => e.Entity)
                    .ToList();
                observation.HasPendingCreateHistoryForStagedPlant = pendingHistories.Any(h =>
                    observation.StagedPlantIds.Contains(h.EntityId) && h.Action == "Create");

                observation.SeamReached = true;
                throw new InvalidOperationException("Simulated write failure during transaction execution for atomic rollback verification.");
            }
        }
    }

    private sealed class BoundedOverflowTestPlantQueries(IPlantQueries inner, long simulatedCandidateCount) : IPlantQueries
    {
        public Task<PlantOpenTasksSnapshotResponse> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default) =>
            inner.GetOpenTasksSnapshotAsync(plantId, ct);

        public Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default) =>
            inner.GetVarietyStatusAsync(varietyId, ct);

        public Task<PlantDetailResponse?> GetDetailAsync(Guid ownerId, Guid plantId, CancellationToken ct = default) =>
            inner.GetDetailAsync(ownerId, plantId, ct);

        public Task<PlantPositionHistoryResponse?> GetPositionHistoryAsync(Guid ownerId, Guid positionId, CancellationToken ct = default) =>
            inner.GetPositionHistoryAsync(ownerId, positionId, ct);

        public Task<long> GetCandidatePositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default) =>
            Task.FromResult(simulatedCandidateCount);

        public Task<long> GetTotalPositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default) =>
            inner.GetTotalPositionCountByRowIdAsync(orchardId, zoneId, rowId, ct);

        public Task<IReadOnlyList<RowCandidatePositionsProjectionResponse>> GetRowCandidatePositionsProjectionAsync(
            Guid orchardId, Guid zoneId, Guid rowId, int limit = 501, CancellationToken ct = default) =>
            inner.GetRowCandidatePositionsProjectionAsync(orchardId, zoneId, rowId, limit, ct);

        public Task<IReadOnlyList<PlantPositionSummaryResponse>> GetPositionsInOrchardAsync(
            Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default) =>
            inner.GetPositionsInOrchardAsync(orchardId, positionIds, ct);

        public Task<IReadOnlyList<PositionPlantClassificationResponse>> GetPositionClassificationAsync(
            Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default) =>
            inner.GetPositionClassificationAsync(orchardId, positionIds, ct);
    }

    [Test]
    public async Task RegisterPlants_WhenPhysicalUniqueIndexConflict_NegativeFallback_EntryGuardPreventsNonPlantMapping()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        using var scope = _factory.Services.CreateScope();
        var originalDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Find an existing Zone entry to use as a non-Plant entity entry
        var zone = await originalDb.Zones.FirstAsync(z => z.MemberOrchardId == seeded.OrchardId);
        var nonPlantEntry = originalDb.Entry(zone);

        var sqlException = CreateControlledSqlException(
            2601,
            "Cannot insert duplicate key row in object 'dbo.Plants' with unique index 'UQ_Plants_ActivePlant_Per_Position'.");

        var dbUpdateException = new DbUpdateException(
            "Controlled simulation of unique constraint collision without Plant entry",
            sqlException,
            entries: [nonPlantEntry]);

        var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
        optionsBuilder.UseSqlServer(CustomWebApplicationFactory.GetIntegrationConnectionString(), x => x.UseNetTopologySuite());
        await using var controlledDb = new ControlledExceptionDbContext(optionsBuilder.Options)
        {
            ExceptionToThrow = dbUpdateException
        };

        var uow = new UnitOfWork(controlledDb);
        var result = await uow.SaveChangesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.UniqueConstraintViolation),
                "When physical index error message contains 'UQ_Plants_ActivePlant_Per_Position' but Entries has no Plant entity, must fall back to CommonErrors.UniqueConstraintViolation.");
            Assert.That(result.Error, Is.Not.EqualTo(PlantErrors.ActivePlantAlreadyExistsAtPosition),
                "Entry guard must prevent mapping to PlantErrors.ActivePlantAlreadyExistsAtPosition when entry is non-Plant.");
        });
    }

    [Test]
    public async Task RegisterPlants_WhenPlantingDateExplicitlyNull_Returns400BadRequest_WithPlantingDateRequired()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId },
            varietyId = seeded.VarietyId,
            plantingDate = (string?)null
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(errors.Any(e => string.Equals(e.GetProperty("field").GetString(), "plantingDate", StringComparison.OrdinalIgnoreCase) && e.GetProperty("code").GetString() == "Plant.PlantingDate.Required"), Is.True,
            "ProblemDetails validationErrors must contain field plantingDate with code Plant.PlantingDate.Required.");
    }

    [Test]
    public async Task RegisterPlants_WhenPlantingDateOmitted_Returns400BadRequest_WithPlantingDateRequired()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId },
            varietyId = seeded.VarietyId
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(errors.Any(e => string.Equals(e.GetProperty("field").GetString(), "plantingDate", StringComparison.OrdinalIgnoreCase) && e.GetProperty("code").GetString() == "Plant.PlantingDate.Required"), Is.True,
            "ProblemDetails validationErrors must contain field plantingDate with code Plant.PlantingDate.Required.");
    }

    [Test]
    public async Task RegisterPlants_WhenPlantingDateInFuture_Returns400BadRequest_WithPlantingDateInFuture()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var futureDate = PlantSpatialSeeder.VietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId },
            varietyId = seeded.VarietyId,
            plantingDate = futureDate
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(errors.Any(e => string.Equals(e.GetProperty("field").GetString(), "plantingDate", StringComparison.OrdinalIgnoreCase) && e.GetProperty("code").GetString() == "Plant.PlantingDate.InFuture"), Is.True,
            "ProblemDetails validationErrors must contain field plantingDate with code Plant.PlantingDate.InFuture.");
    }

    [Test]
    public async Task RegisterPlants_WhenVarietyNotFound_Returns404NotFound()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { seeded.PositionId },
            varietyId = Guid.NewGuid(),
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Variety.NotFound"));
    }

    [Test]
    public async Task RegisterPlants_WhenInitialStatusOmitted_DefaultsToActive_Returns201Created()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPos = await SeedEmptyPositionAsync(seeded.PositionId, 981);

        var body = new
        {
            mode = "SelectedPositions",
            positionIds = new[] { emptyPos },
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            // initialStatus omitted
        };

        var response = await PostRegisterPlantsAsync(seeded.OrchardId, owner.Token, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var createdPlant = await db.Plants.SingleAsync(p => p.PlantPositionId == emptyPos);
        Assert.That(createdPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active),
            "Plant registered with omitted initialStatus must default to Active lifecycle status.");
    }

    private sealed class ControlledExceptionDbContext(DbContextOptions<ApplicationDbContext> options)
        : ApplicationDbContext(options)
    {
        public DbUpdateException? ExceptionToThrow { get; set; }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            return base.SaveChangesAsync(cancellationToken);
        }
    }

    private static SqlException CreateControlledSqlException(int errorNumber, string message)
    {
        var errorCollectionCtor = typeof(SqlErrorCollection).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).First();
        var errorCollection = (SqlErrorCollection)errorCollectionCtor.Invoke(null);

        var errorCtor = typeof(SqlError).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
            .OrderByDescending(c => c.GetParameters().Length)
            .First();

        var errorParams = errorCtor.GetParameters();
        var args = new object?[errorParams.Length];
        for (var i = 0; i < errorParams.Length; i++)
        {
            var p = errorParams[i];
            if (p.ParameterType == typeof(int) && (p.Name?.Contains("info", StringComparison.OrdinalIgnoreCase) == true || p.Name?.Contains("number", StringComparison.OrdinalIgnoreCase) == true))
            {
                args[i] = errorNumber;
            }
            else if (p.ParameterType == typeof(string) && p.Name?.Contains("message", StringComparison.OrdinalIgnoreCase) == true)
            {
                args[i] = message;
            }
            else if (p.ParameterType == typeof(int))
            {
                args[i] = 1;
            }
            else if (p.ParameterType == typeof(byte))
            {
                args[i] = (byte)1;
            }
            else if (p.ParameterType == typeof(string))
            {
                args[i] = "server";
            }
            else
            {
                args[i] = null;
            }
        }

        var sqlError = (SqlError)errorCtor.Invoke(args);

        var addMethod = typeof(SqlErrorCollection).GetMethod("Add", BindingFlags.NonPublic | BindingFlags.Instance, [typeof(SqlError)])
            ?? typeof(SqlErrorCollection).GetMethod("Add", BindingFlags.NonPublic | BindingFlags.Instance);
        addMethod?.Invoke(errorCollection, [sqlError]);

        var createExMethod = typeof(SqlException).GetMethod("CreateException", BindingFlags.NonPublic | BindingFlags.Static, [typeof(SqlErrorCollection), typeof(string)])
            ?? typeof(SqlException).GetMethods(BindingFlags.NonPublic | BindingFlags.Static).FirstOrDefault(m => m.Name.Contains("Create") && m.GetParameters().Length >= 2);

        if (createExMethod is not null)
        {
            return (SqlException)createExMethod.Invoke(null, [errorCollection, "11.0.0"])!;
        }

        var exCtor = typeof(SqlException).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).First();
        var exParams = exCtor.GetParameters();
        var exArgs = new object?[exParams.Length];
        for (var i = 0; i < exParams.Length; i++)
        {
            if (exParams[i].ParameterType == typeof(string))
            {
                exArgs[i] = message;
            }
            else if (exParams[i].ParameterType == typeof(SqlErrorCollection))
            {
                exArgs[i] = errorCollection;
            }
            else if (exParams[i].ParameterType == typeof(Guid))
            {
                exArgs[i] = Guid.NewGuid();
            }
            else
            {
                exArgs[i] = null;
            }
        }

        return (SqlException)exCtor.Invoke(exArgs);
    }
}
