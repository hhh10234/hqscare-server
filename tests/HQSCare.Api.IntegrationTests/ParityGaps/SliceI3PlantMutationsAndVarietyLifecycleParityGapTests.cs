using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

[TestFixture]
public sealed class SliceI3PlantMutationsAndVarietyLifecycleParityGapTests
{
    private const string _primaryStaleToken = "AQIDBAUGBwg=";
    private const string _fallbackStaleToken = "CAcGBQQDAgE=";
    private const string _rfc9457Type = "https://datatracker.ietf.org/doc/html/rfc9457";
    private const string _problemJsonMediaType = "application/problem+json";
    private const string _wateringInstructions = "Water morning and evening";

    private static readonly LifecycleProductCare _wateringCare = new("Watering", 7, "2.5000", _wateringInstructions);
    private static readonly LifecycleProductCare _fertilizingCare = new("Fertilizing", 14, "3.7500", "Apply carefully");
    private static readonly LifecycleProductCare _sprayingCare = new("Spraying", 10, "1.5000", "Follow label instructions");

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Regex _sha256HexRegex = new("^[0-9A-F]{64}$", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private static readonly string[] _invalidNewStatusValues = ["Ended", "Active"];
    private static readonly string[] _authModes = ["anonymous", "invalid-bearer"];
    private static readonly string[] _controllerActionMethods =
    [
        nameof(VarietyLifecyclesController.CreateAsync),
        nameof(VarietyLifecyclesController.UpdateAsync),
        nameof(VarietyLifecyclesController.GetByIdAsync),
        nameof(VarietyLifecyclesController.GetCurrentByVarietyAsync),
        nameof(VarietyLifecyclesController.GetPagedAsync),
        nameof(VarietyLifecyclesController.GetVersionsAsync),
        nameof(VarietyLifecyclesController.AcknowledgeAdoptionAsync),
        nameof(VarietyLifecyclesController.GetExceptionsAsync),
        nameof(VarietyLifecyclesController.ReviewExceptionAsync)
    ];

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory(
            redisKeyPrefix: "w2b-i3-" + Guid.NewGuid().ToString("N")[..8],
            permitLimit: 10000);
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

    #region PIU Parity Gaps (IT-PIU-006, 007, 009, 012, 014, 018, 019)

    [Test]
    public async Task IT_PIU_006_UpdateInformation_Unauthenticated_Returns401ProblemDetails()
    {
        var today = PlantSpatialSeeder.VietnamToday();
        var body = new UpdatePlantInformationRequest(Guid.NewGuid(), today.AddDays(-1), "Updated", _primaryStaleToken);

        using var response = await _client.PutAsJsonAsync($"/api/plants/{Guid.NewGuid()}", body);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task IT_PIU_007_UpdateInformation_CooperativeRepresentativeRole_Returns403AuthForbidden()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var coopRep = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var today = PlantSpatialSeeder.VietnamToday();

        using var client = CreateAuthorizedClient(_factory, coopRep.Token);
        var request = new UpdatePlantInformationRequest(seeded.VarietyId, today.AddDays(-2), "Coop edit", _primaryStaleToken);
        using var response = await client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.PlantingDate, Is.EqualTo(seeded.PlantingDate));
        Assert.That(persisted.Notes, Is.Null);
    }

    [Test]
    public async Task IT_PIU_009_UpdateInformation_ForeignOwner_Returns404PlantNotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        using var clientB = CreateAuthorizedClient(_factory, ownerB.Token);
        var request = new UpdatePlantInformationRequest(seeded.VarietyId, today.AddDays(-5), "Foreign attack", _primaryStaleToken);
        using var response = await clientB.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);

        await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound, "Plant.NotFound");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.PlantingDate, Is.EqualTo(seeded.PlantingDate));
        Assert.That(persisted.Notes, Is.Null);
    }

    [Test]
    public async Task IT_PIU_012_UpdateInformation_StaleRowVersionWithDynamicCheck_Returns409AndLeavesDbUnchanged()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var detail = await client.GetFromJsonAsync<PlantDetailResponse>($"/api/plants/{seeded.PlantId}", _jsonOptions);
        Assert.That(detail, Is.Not.Null);
        var liveBytes = detail!.RowVersion;
        Assert.That(liveBytes.Length, Is.EqualTo(8));

        var staleToken = SelectDistinctStaleToken(liveBytes);
        var request = new UpdatePlantInformationRequest(seeded.VarietyId, today.AddDays(-4), "Stale update", staleToken);
        using var response = await client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var historyCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId);
        Assert.That(persisted.PlantingDate, Is.EqualTo(seeded.PlantingDate));
        Assert.That(persisted.RowVersion.SequenceEqual(liveBytes), Is.True);
        Assert.That(historyCount, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_PIU_014_UpdateInformation_AllSaveRaces_Return409CommonConcurrencyConflictForLoser()
    {
        var today = PlantSpatialSeeder.VietnamToday();

        // (a) Update vs Update
        await RunPlantInformationSaveRaceAsync(
            winnerAction: async (winnerClient, seeded, liveRowVersion, newVarietyId) =>
            {
                var winReq = new UpdatePlantInformationRequest(newVarietyId, today.AddDays(-6), "Winner update", liveRowVersion);
                using var winResp = await winnerClient.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", winReq);
                Assert.That(winResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            },
            verifySql: async (db, seeded, newVarietyId) =>
            {
                var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
                Assert.That(plant.VarietyId, Is.EqualTo(newVarietyId));
                Assert.That(plant.Notes, Is.EqualTo("Winner update"));
                var histories = await db.ChangeHistories.AsNoTracking()
                    .Where(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId)
                    .ToListAsync();
                Assert.That(histories, Has.Count.EqualTo(1));
                Assert.That(histories[0].Action, Is.EqualTo("Update"));
            });

        // (b) Update vs StatusChange
        await RunPlantInformationSaveRaceAsync(
            winnerAction: async (winnerClient, seeded, liveRowVersion, _) =>
            {
                var statusReq = new { newStatus = "Dead", effectiveDate = today.AddDays(-1), reason = "Winner status kill", rowVersion = liveRowVersion };
                using var winResp = await winnerClient.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", statusReq);
                Assert.That(winResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            },
            verifySql: async (db, seeded, _) =>
            {
                var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
                Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
                Assert.That(plant.StatusReason, Is.EqualTo("Winner status kill"));
                var histories = await db.ChangeHistories.AsNoTracking()
                    .Where(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId)
                    .ToListAsync();
                Assert.That(histories, Has.Count.EqualTo(1));
                Assert.That(histories[0].Action, Is.EqualTo("StatusChange"));
            });

        // (c) Update vs Replacement
        await RunPlantInformationSaveRaceAsync(
            winnerAction: async (winnerClient, seeded, liveRowVersion, newVarietyId) =>
            {
                var replaceReq = new
                {
                    currentPlantId = seeded.PlantId,
                    varietyId = newVarietyId,
                    plantingDate = today.AddDays(-1),
                    reason = "Winner replaced plant",
                    rowVersion = liveRowVersion
                };
                using var winResp = await winnerClient.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", replaceReq);
                Assert.That(winResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            },
            verifySql: async (db, seeded, newVarietyId) =>
            {
                var plantsAtPosition = await db.Plants.AsNoTracking()
                    .Where(p => p.PlantPositionId == seeded.PositionId)
                    .ToListAsync();
                Assert.That(plantsAtPosition, Has.Count.EqualTo(2));
                var oldPlant = plantsAtPosition.Single(p => p.Id == seeded.PlantId);
                var newPlant = plantsAtPosition.Single(p => p.Id != seeded.PlantId);
                Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
                Assert.That(oldPlant.VarietyId, Is.EqualTo(seeded.VarietyId));
                Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
                Assert.That(newPlant.VarietyId, Is.EqualTo(newVarietyId));

                var oldHistories = await db.ChangeHistories.AsNoTracking()
                    .Where(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId)
                    .ToListAsync();
                var newHistories = await db.ChangeHistories.AsNoTracking()
                    .Where(h => h.EntityType == "Plant" && h.EntityId == newPlant.Id)
                    .ToListAsync();
                Assert.That(oldHistories, Has.Count.EqualTo(1));
                Assert.That(oldHistories[0].Action, Is.EqualTo("StatusChange"));
                Assert.That(newHistories, Has.Count.EqualTo(1));
                Assert.That(newHistories[0].Action, Is.EqualTo("Create"));
            });
    }

    [Test]
    public async Task IT_PIU_018_UpdateInformation_RowVersionOmittedBlankAndMalformed_Returns400ValidationCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var dateStr = PlantSpatialSeeder.VietnamToday().AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var client = CreateAuthorizedClient(_factory, owner.Token);

        // (a) omitted rowVersion
        var omittedJson = $"{{\"varietyId\":\"{seeded.VarietyId}\",\"plantingDate\":\"{dateStr}\",\"notes\":\"Omitted rv\"}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/plants/{seeded.PlantId}", omittedJson))
        {
            await AssertValidationErrorAsync(resp, "rowVersion", "Plant.RowVersion.Required");
        }

        // (b) blank rowVersion
        var blankJson = $"{{\"varietyId\":\"{seeded.VarietyId}\",\"plantingDate\":\"{dateStr}\",\"notes\":\"Blank rv\",\"rowVersion\":\"\"}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/plants/{seeded.PlantId}", blankJson))
        {
            await AssertValidationErrorAsync(resp, "rowVersion", "Plant.RowVersion.Required");
        }

        // (c) malformed rowVersion
        var malformedJson = $"{{\"varietyId\":\"{seeded.VarietyId}\",\"plantingDate\":\"{dateStr}\",\"notes\":\"Bad rv\",\"rowVersion\":\"not-a-valid-8-byte-base64\"}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/plants/{seeded.PlantId}", malformedJson))
        {
            await AssertValidationErrorAsync(resp, "rowVersion", "Plant.RowVersion.InvalidFormat");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.PlantingDate, Is.EqualTo(seeded.PlantingDate));
        Assert.That(persisted.Notes, Is.Null);
    }

    [Test]
    public async Task IT_PIU_019_UpdateInformation_RequiredFieldsFutureDateAndNotesTooLong_Returns400ValidationCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var detail = await client.GetFromJsonAsync<PlantDetailResponse>($"/api/plants/{seeded.PlantId}", _jsonOptions);
        Assert.That(detail, Is.Not.Null);
        var liveToken = Convert.ToBase64String(detail!.RowVersion);

        // (a) missing varietyId and plantingDate
        var missingJson = $"{{\"rowVersion\":{JsonSerializer.Serialize(liveToken)}}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/plants/{seeded.PlantId}", missingJson))
        {
            using var doc = await AssertValidationProblemAsync(resp);
            AssertContainsValidationError(doc.RootElement, "varietyId", "Plant.VarietyId.Required");
            AssertContainsValidationError(doc.RootElement, "plantingDate", "Plant.PlantingDate.Required");
        }

        // (b) future plantingDate
        var futureReq = new UpdatePlantInformationRequest(seeded.VarietyId, today.AddDays(1), "Future date", liveToken);
        using (var resp = await client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", futureReq))
        {
            await AssertValidationErrorAsync(resp, "plantingDate", "Plant.PlantingDate.InFuture");
        }

        // (c) notes 501 characters
        var longNotesReq = new UpdatePlantInformationRequest(seeded.VarietyId, today.AddDays(-2), new string('n', 501), liveToken);
        using (var resp = await client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", longNotesReq))
        {
            await AssertValidationErrorAsync(resp, "notes", "Plant.Notes.TooLong");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.PlantingDate, Is.EqualTo(seeded.PlantingDate));
        Assert.That(persisted.Notes, Is.Null);
    }

    #endregion

    #region CPS Parity Gaps (IT-CPS-001, 005, 007, 008, 009, 016, 017, 018, 021, 022, 023)

    [Test]
    public async Task IT_CPS_001_ChangeStatus_ActiveToDead_Returns200EmptyBodyAdvancesRowVersionAndAudits()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var effectiveDate = PlantSpatialSeeder.VietnamToday();
        const string reason = "Tree died after flooding.";

        byte[] preCallRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var beforePlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            preCallRowVersion = beforePlant.RowVersion;
        }

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            newStatus = "Dead",
            effectiveDate,
            reason,
            rowVersion = Convert.ToBase64String(preCallRowVersion)
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", payload);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawBody = await response.Content.ReadAsStringAsync();
        Assert.That(rawBody, Is.Empty);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var afterPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(afterPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
        Assert.That(afterPlant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
        Assert.That(afterPlant.StatusReason, Is.EqualTo(reason));
        Assert.That(afterPlant.RowVersion.SequenceEqual(preCallRowVersion), Is.False);

        var histories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId)
            .ToListAsync();
        Assert.That(histories, Has.Count.EqualTo(1));
        Assert.That(histories[0].Action, Is.EqualTo("StatusChange"));
        Assert.That(histories[0].ChangedBy, Is.EqualTo(owner.UserId));
        Assert.That(histories[0].ActorType, Is.EqualTo(ActorType.User));
        Assert.That(histories[0].Reason, Is.EqualTo(reason));
    }

    [Test]
    public async Task IT_CPS_005_ChangeStatus_NonOrchardOwnerRoles_Return403AuthForbidden()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var coopRep = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var effectiveDate = PlantSpatialSeeder.VietnamToday();

        var body = new
        {
            newStatus = "Dead",
            effectiveDate,
            reason = "Unauthorized role check",
            rowVersion = _primaryStaleToken
        };

        using var coopClient = CreateAuthorizedClient(_factory, coopRep.Token);
        using (var coopResponse = await coopClient.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", body))
        {
            await AssertProblemDetailsAsync(coopResponse, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using var adminClient = CreateAuthorizedClient(_factory, adminToken);
        using (var adminResponse = await adminClient.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", body))
        {
            await AssertProblemDetailsAsync(adminResponse, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task IT_CPS_007_ChangeStatus_TerminalPlant_Returns409AndLeavesDbUnchanged()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);

        byte[] preRowVersion;
        DateOnly preEffectiveDate;
        string? preReason;
        PlantLifecycleStatus preStatus;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var before = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            preRowVersion = before.RowVersion;
            preEffectiveDate = before.StatusEffectiveDate;
            preReason = before.StatusReason;
            preStatus = before.LifecycleStatus;
        }

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            newStatus = "Dead",
            effectiveDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Attempt second ending",
            rowVersion = Convert.ToBase64String(preRowVersion)
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "Plant.CannotChangeTerminalPlant");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var after = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var historyCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId);
        Assert.That(after.LifecycleStatus, Is.EqualTo(preStatus));
        Assert.That(after.StatusEffectiveDate, Is.EqualTo(preEffectiveDate));
        Assert.That(after.StatusReason, Is.EqualTo(preReason));
        Assert.That(after.RowVersion.SequenceEqual(preRowVersion), Is.True);
        Assert.That(historyCount, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CPS_008_ChangeStatus_InactiveOrchard_Returns409AndLeavesPlantActive()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        var liveRowVersion = await GetPlantRowVersionBase64Async(seeded.PlantId);

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            newStatus = "Dead",
            effectiveDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Orchard suspended",
            rowVersion = liveRowVersion
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "MemberOrchard.OrchardInactive");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(Convert.ToBase64String(persisted.RowVersion), Is.EqualTo(liveRowVersion));
    }

    [Test]
    public async Task IT_CPS_009_ChangeStatus_StaleRowVersionWithDynamicFallback_Returns409AndPreservesDb()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var liveBytes = await GetPlantRowVersionBytesAsync(seeded.PlantId);
        var staleToken = SelectDistinctStaleToken(liveBytes);

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            newStatus = "Dead",
            effectiveDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Stale status change",
            rowVersion = staleToken
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var historyCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId);
        Assert.That(persisted.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(persisted.RowVersion.SequenceEqual(liveBytes), Is.True);
        Assert.That(historyCount, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CPS_016_ChangeStatus_MissingAndExcessiveReason_Returns400ValidationCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);
        var dateStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var client = CreateAuthorizedClient(_factory, owner.Token);

        // (a) explicit null reason and omitted reason
        var nullReasonJson = $"{{\"newStatus\":\"Dead\",\"effectiveDate\":\"{dateStr}\",\"reason\":null,\"rowVersion\":{JsonSerializer.Serialize(liveToken)}}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/{seeded.PlantId}/status-changes", nullReasonJson))
        {
            await AssertValidationErrorAsync(resp, "reason", "Plant.Reason.Required");
        }

        var omittedReasonJson = $"{{\"newStatus\":\"Dead\",\"effectiveDate\":\"{dateStr}\",\"rowVersion\":{JsonSerializer.Serialize(liveToken)}}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/{seeded.PlantId}/status-changes", omittedReasonJson))
        {
            await AssertValidationErrorAsync(resp, "reason", "Plant.Reason.Required");
        }

        // (b) 501-character reason
        var tooLongPayload = new
        {
            newStatus = "Dead",
            effectiveDate = PlantSpatialSeeder.VietnamToday(),
            reason = new string('a', 501),
            rowVersion = liveToken
        };
        using (var resp = await client.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", tooLongPayload))
        {
            await AssertValidationErrorAsync(resp, "reason", "Plant.Reason.TooLong");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task IT_CPS_017_ChangeStatus_InvalidNewStatusEndedAndActive_Returns400InvalidValue()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);
        var today = PlantSpatialSeeder.VietnamToday();

        using var client = CreateAuthorizedClient(_factory, owner.Token);

        foreach (var invalidStatus in _invalidNewStatusValues)
        {
            var payload = new
            {
                newStatus = invalidStatus,
                effectiveDate = today,
                reason = "Invalid target status check",
                rowVersion = liveToken
            };
            using var resp = await client.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", payload);
            await AssertValidationErrorAsync(resp, "newStatus", "Plant.NewStatus.InvalidValue");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(persisted.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task IT_CPS_018_ChangeStatus_RowVersionWireMatrixAndTrimmedValid_ReturnsExpectedStatuses()
    {
        var dateStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        (string Label, string RowVersionJsonPart, string ExpectedCode)[] invalidCases =
        [
            ("a-omitted", string.Empty, "Plant.RowVersion.Required"),
            ("b-blank", ",\"rowVersion\":\"\"", "Plant.RowVersion.Required"),
            ("c-whitespace", ",\"rowVersion\":\"   \"", "Plant.RowVersion.Required"),
            ("d-null", ",\"rowVersion\":null", "Plant.RowVersion.Required"),
            ("e-malformed", ",\"rowVersion\":\"malformed-string\"", "Plant.RowVersion.InvalidFormat"),
            ("f-1-byte", ",\"rowVersion\":\"AQ==\"", "Plant.RowVersion.InvalidFormat"),
            ("g-9-bytes", ",\"rowVersion\":\"AQIDBAUGBwgJ\"", "Plant.RowVersion.InvalidFormat")
        ];

        foreach (var (label, rvPart, expectedCode) in invalidCases)
        {
            var variantOwner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, variantOwner.UserId);
            using var variantClient = CreateAuthorizedClient(_factory, variantOwner.Token);
            var json = $"{{\"newStatus\":\"Dead\",\"effectiveDate\":\"{dateStr}\",\"reason\":\"Wire {label}\"{rvPart}}}";
            using var resp = await SendRawJsonAsync(variantClient, HttpMethod.Post, $"/api/plants/{seeded.PlantId}/status-changes", json);
            await AssertValidationErrorAsync(resp, "rowVersion", expectedCode, label);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(persisted.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active), label);
        }

        // (h) valid matching token wrapped with surrounding whitespace on fresh fixture
        var freshOwner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var freshPlant = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, freshOwner.UserId);
        using var freshClient = CreateAuthorizedClient(_factory, freshOwner.Token);
        var preBytes = await GetPlantRowVersionBytesAsync(freshPlant.PlantId);
        var wrappedToken = $"  {Convert.ToBase64String(preBytes)}  ";
        var validJson = $"{{\"newStatus\":\"Dead\",\"effectiveDate\":\"{dateStr}\",\"reason\":\"Trimmed valid token\",\"rowVersion\":{JsonSerializer.Serialize(wrappedToken)}}}";
        using var okResp = await SendRawJsonAsync(freshClient, HttpMethod.Post, $"/api/plants/{freshPlant.PlantId}/status-changes", validJson);

        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await okResp.Content.ReadAsStringAsync(), Is.Empty);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var after = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == freshPlant.PlantId);
        Assert.That(after.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
        Assert.That(after.RowVersion.SequenceEqual(preBytes), Is.False);
    }

    [Test]
    public async Task IT_CPS_021_ChangeStatus_NonGuidRoute_Returns404EndpointNotFound()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var body = new
        {
            newStatus = "Dead",
            effectiveDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Bad route",
            rowVersion = _primaryStaleToken
        };

        using var response = await client.PostAsJsonAsync("/api/plants/not-a-guid/status-changes", body);

        await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound, "Common.EndpointNotFound");
    }

    [Test]
    public async Task IT_CPS_022_ChangeStatus_MalformedJsonAndInvalidInputType_Returns400ValidationCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var client = CreateAuthorizedClient(_factory, owner.Token);

        // (a) malformed JSON
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/{seeded.PlantId}/status-changes", "{bad"))
        {
            using var doc = await AssertValidationProblemAsync(resp);
            AssertContainsValidationError(doc.RootElement, string.Empty, "Common.InvalidJsonFormat");
        }

        // (b) invalid input type
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/{seeded.PlantId}/status-changes", "{\"effectiveDate\": \"not-a-date\"}"))
        {
            using var doc = await AssertValidationProblemAsync(resp);
            AssertContainsValidationError(doc.RootElement, "effectiveDate", "Common.InvalidInputType");
        }
    }

    [Test]
    public async Task IT_CPS_023_ChangeStatus_TransactionFaultBeforeCommit_Returns500AndRollsBackAtomically()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var preBytes = await GetPlantRowVersionBytesAsync(seeded.PlantId);

        var commandInterceptor = new PlantInformationTestInterceptor { SimulateAuditFailure = true };
        var txInterceptor = new PlantInformationTransactionInterceptor(commandInterceptor);

        using var isolatedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(commandInterceptor);
                services.AddSingleton<IInterceptor>(txInterceptor);
            });
        });

        using var client = isolatedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        var payload = new
        {
            newStatus = "Dead",
            effectiveDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Fault rollback check",
            rowVersion = Convert.ToBase64String(preBytes)
        };

        using var response = await client.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(commandInterceptor.AtLeastOneWriteCompleted, Is.True);
        Assert.That(commandInterceptor.FaultTriggeredBeforeCommit, Is.True);
        Assert.That(txInterceptor.RolledBackInvoked || txInterceptor.FailedInvoked, Is.True);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var historyCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId);
        Assert.That(persisted.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(persisted.RowVersion.SequenceEqual(preBytes), Is.True);
        Assert.That(historyCount, Is.EqualTo(0));
    }

    #endregion

    #region RPL Parity Gaps (IT-RPL-002, 006, 007, 008, 009, 010, 011, 014, 015, 016, 018, 019, 021, 026, 027, 028)

    [Test]
    public async Task IT_RPL_002_Replace_EndedPlant_Returns201WithLocationAndSingleCreateHistory()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var plantingDate = PlantSpatialSeeder.VietnamToday();

        DateOnly preEffectiveDate;
        string? preReason;
        byte[] preRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var before = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            preEffectiveDate = before.StatusEffectiveDate;
            preReason = before.StatusReason;
            preRowVersion = before.RowVersion;
        }

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            currentPlantId = (Guid?)null,
            varietyId = newVarietyId,
            plantingDate,
            reason = (string?)null,
            rowVersion = (string?)null
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await response.Content.ReadFromJsonAsync<ReplacePlantResponse>(_jsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(dto!.Id, Is.Not.EqualTo(Guid.Empty));
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/plants/{dto.Id}"));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var newPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == dto.Id);
        Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
        Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(preEffectiveDate));
        Assert.That(oldPlant.StatusReason, Is.EqualTo(preReason));
        Assert.That(oldPlant.RowVersion.SequenceEqual(preRowVersion), Is.True);

        Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(newPlant.PlantPositionId, Is.EqualTo(seeded.PositionId));
        Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(seeded.PlantId));
        Assert.That(newPlant.VarietyId, Is.EqualTo(newVarietyId));
        Assert.That(newPlant.PlantingDate, Is.EqualTo(plantingDate));

        var oldHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId)
            .ToListAsync();
        var newHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Plant" && h.EntityId == newPlant.Id)
            .ToListAsync();
        Assert.That(oldHistories, Is.Empty);
        Assert.That(newHistories, Has.Count.EqualTo(1));
        Assert.That(newHistories[0].Action, Is.EqualTo("Create"));
        Assert.That(newHistories[0].Reason, Is.Null);
        Assert.That(newHistories[0].ChangedBy, Is.EqualTo(owner.UserId));
    }

    [Test]
    public async Task IT_RPL_006_Replace_EmptyPositionNeverPlanted_Returns409AndZeroSqlPlants()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var emptyPos = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner.UserId);

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            currentPlantId = (Guid?)null,
            varietyId = emptyPos.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = (string?)null,
            rowVersion = (string?)null
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/positions/{emptyPos.PositionId}/replacements", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "Plant.NoPlantToReplace");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var countAtPosition = await db.Plants.AsNoTracking().CountAsync(p => p.PlantPositionId == emptyPos.PositionId);
        Assert.That(countAtPosition, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_RPL_007_Replace_AnonymousAndNonOwnerRoles_Return401And403()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var coopRep = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Role test",
            rowVersion = _primaryStaleToken
        };

        // (a) anonymous
        using (var anonResp = await _client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload))
        {
            await AssertProblemDetailsAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        // (b) Admin
        using var adminClient = CreateAuthorizedClient(_factory, adminToken);
        using (var adminResp = await adminClient.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload))
        {
            await AssertProblemDetailsAsync(adminResp, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        // (c) CooperativeRepresentative
        using var coopClient = CreateAuthorizedClient(_factory, coopRep.Token);
        using (var coopResp = await coopClient.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload))
        {
            await AssertProblemDetailsAsync(coopResp, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(1));
        Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task IT_RPL_008_Replace_InactiveOrchard_Returns409AndLeavesPlantActive()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Inactive orchard replacement",
            rowVersion = liveToken
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "MemberOrchard.OrchardInactive");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(1));
        Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task IT_RPL_009_Replace_MissingOrInactiveVariety_Returns404And409WithUnchangedDb()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var retiredVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services, retired: true);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);
        var today = PlantSpatialSeeder.VietnamToday();

        using var client = CreateAuthorizedClient(_factory, owner.Token);

        // (a) non-existent variety
        var missingPayload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = Guid.NewGuid(),
            plantingDate = today,
            reason = "Missing variety",
            rowVersion = liveToken
        };
        using (var resp = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", missingPayload))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.NotFound, "Variety.NotFound");
        }

        // (b) retired variety
        var retiredPayload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = retiredVarietyId,
            plantingDate = today,
            reason = "Retired variety",
            rowVersion = liveToken
        };
        using (var resp = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", retiredPayload))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "Variety.Inactive");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(1));
        Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(plants[0].VarietyId, Is.EqualTo(seeded.VarietyId));
    }

    [Test]
    public async Task IT_RPL_010_Replace_UnconfirmedOpenTask_Returns409WithFullOpenTaskItemFields()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);
        var expectedExecutionDate = PlantSpatialSeeder.VietnamToday().AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = newVarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Unconfirmed replacement",
            rowVersion = liveToken
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload);

        using var doc = await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "Plant.OpenTasksNotConfirmed");
        var root = doc.RootElement;
        Assert.That(root.GetProperty("openTaskCount").GetInt32(), Is.EqualTo(1));
        var version = root.GetProperty("openTasksVersion").GetString();
        Assert.That(version, Is.Not.Null);
        Assert.That(_sha256HexRegex.IsMatch(version!), Is.True);

        var openTasks = root.GetProperty("openTasks");
        Assert.That(openTasks.ValueKind, Is.EqualTo(JsonValueKind.Array));
        Assert.That(openTasks.GetArrayLength(), Is.EqualTo(1));

        var taskJson = openTasks[0];
        Assert.That(taskJson.GetProperty("id").GetGuid(), Is.EqualTo(taskId));
        Assert.That(taskJson.GetProperty("taskType").GetString(), Is.EqualTo("Corrective"));
        Assert.That(taskJson.GetProperty("targetScope").GetString(), Is.EqualTo("Plant"));
        Assert.That(taskJson.GetProperty("status").GetString(), Is.EqualTo("Scheduled"));
        Assert.That(taskJson.GetProperty("executionDate").GetString(), Is.EqualTo(expectedExecutionDate));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(1));
        Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task IT_RPL_011_Replace_ConfirmedOpenTask_Returns201WithLocationAndPreservesTask()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);
        var today = PlantSpatialSeeder.VietnamToday();

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var step1Payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = newVarietyId,
            plantingDate = today,
            reason = "Confirmed replacement",
            rowVersion = liveToken
        };
        string openTasksVersion;
        using (var step1Resp = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", step1Payload))
        {
            using var step1Doc = await AssertProblemDetailsAsync(step1Resp, HttpStatusCode.Conflict, "Plant.OpenTasksNotConfirmed");
            openTasksVersion = step1Doc.RootElement.GetProperty("openTasksVersion").GetString()!;
        }

        var step2Payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = newVarietyId,
            plantingDate = today,
            reason = "Confirmed replacement",
            confirmedOpenTasksVersion = openTasksVersion,
            rowVersion = liveToken
        };
        using var step2Resp = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", step2Payload);

        Assert.That(step2Resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await step2Resp.Content.ReadFromJsonAsync<ReplacePlantResponse>(_jsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(step2Resp.Headers.Location?.ToString(), Is.EqualTo($"/api/plants/{dto!.Id}"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var newPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == dto.Id);
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
        Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(seeded.PlantId));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
    }

    [Test]
    public async Task IT_RPL_014_Replace_ChronologyBounds_Return400AndPreserveDb()
    {
        var ownerEnded = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var ownerActive = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var endedPlant = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerEnded.UserId, plantAlreadyEnded: true);
        var activePlant = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerActive.UserId);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var activeToken = await GetPlantRowVersionBase64Async(activePlant.PlantId);
        var today = PlantSpatialSeeder.VietnamToday();

        DateOnly endedEffectiveDate;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            endedEffectiveDate = (await db.Plants.AsNoTracking().SingleAsync(p => p.Id == endedPlant.PlantId)).StatusEffectiveDate;
        }

        using var clientEnded = CreateAuthorizedClient(_factory, ownerEnded.Token);
        using var clientActive = CreateAuthorizedClient(_factory, ownerActive.Token);

        // (a) ended predecessor: plantingDate before old StatusEffectiveDate
        var beforeEndPayload = new
        {
            currentPlantId = (Guid?)null,
            varietyId = newVarietyId,
            plantingDate = endedEffectiveDate.AddDays(-10),
            reason = (string?)null,
            rowVersion = (string?)null
        };
        using (var resp = await clientEnded.PostAsJsonAsync($"/api/plants/positions/{endedPlant.PositionId}/replacements", beforeEndPayload))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.BadRequest, "Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate");
        }

        // (b) active predecessor: plantingDate before old PlantingDate
        var beforeActivePayload = new
        {
            currentPlantId = activePlant.PlantId,
            varietyId = newVarietyId,
            plantingDate = activePlant.PlantingDate.AddDays(-1),
            reason = "Before active planting date",
            rowVersion = activeToken
        };
        using (var resp = await clientActive.PostAsJsonAsync($"/api/plants/positions/{activePlant.PositionId}/replacements", beforeActivePayload))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.BadRequest, "Plant.StatusEffectiveDateBeforePlantingDate");
        }

        // (c) future plantingDate
        var futurePayload = new
        {
            currentPlantId = activePlant.PlantId,
            varietyId = newVarietyId,
            plantingDate = today.AddDays(2),
            reason = "Future planting date",
            rowVersion = activeToken
        };
        using (var resp = await clientActive.PostAsJsonAsync($"/api/plants/positions/{activePlant.PositionId}/replacements", futurePayload))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.BadRequest, "Plant.PlantingDateInFuture");
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.Plants.AsNoTracking().CountAsync(p => p.PlantPositionId == endedPlant.PositionId), Is.EqualTo(1));
        Assert.That(await verifyDb.Plants.AsNoTracking().CountAsync(p => p.PlantPositionId == activePlant.PositionId), Is.EqualTo(1));
        Assert.That((await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == activePlant.PlantId)).LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task IT_RPL_015_Replace_CommandValidationBounds_Return400ValidationCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);
        var dateStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var client = CreateAuthorizedClient(_factory, owner.Token);

        // (a) omitted varietyId
        var noVarietyJson = $"{{\"currentPlantId\":\"{seeded.PlantId}\",\"plantingDate\":\"{dateStr}\",\"reason\":\"r\",\"rowVersion\":{JsonSerializer.Serialize(liveToken)}}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/positions/{seeded.PositionId}/replacements", noVarietyJson))
        {
            await AssertValidationErrorAsync(resp, "varietyId", "Plant.VarietyId.Required");
        }

        // (b) omitted plantingDate
        var noDateJson = $"{{\"currentPlantId\":\"{seeded.PlantId}\",\"varietyId\":\"{seeded.VarietyId}\",\"reason\":\"r\",\"rowVersion\":{JsonSerializer.Serialize(liveToken)}}}";
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/positions/{seeded.PositionId}/replacements", noDateJson))
        {
            await AssertValidationErrorAsync(resp, "plantingDate", "Plant.PlantingDate.Required");
        }

        // (c) 501-character reason
        var longReasonPayload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = new string('a', 501),
            rowVersion = liveToken
        };
        using (var resp = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", longReasonPayload))
        {
            await AssertValidationErrorAsync(resp, "reason", "Plant.Reason.TooLong");
        }

        // (d) 65-character confirmedOpenTasksVersion
        var longConfirmPayload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Valid reason",
            confirmedOpenTasksVersion = new string('A', 65),
            rowVersion = liveToken
        };
        using (var resp = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", longConfirmPayload))
        {
            await AssertValidationErrorAsync(resp, "confirmedOpenTasksVersion", "Plant.ConfirmedOpenTasksVersion.TooLong");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Plants.AsNoTracking().CountAsync(p => p.PlantPositionId == seeded.PositionId), Is.EqualTo(1));
    }

    [Test]
    public async Task IT_RPL_016_Replace_CurrentPlantIdentityMismatch_Returns409CurrentPlantChanged()
    {
        var ownerActive = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var ownerEnded = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var activeSeeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerActive.UserId);
        var endedSeeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerEnded.UserId, plantAlreadyEnded: true);
        var dateStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var clientActive = CreateAuthorizedClient(_factory, ownerActive.Token);
        using var clientEnded = CreateAuthorizedClient(_factory, ownerEnded.Token);

        // (a) active plant at position, client omits currentPlantId & rowVersion
        var omittedJson = $"{{\"varietyId\":\"{activeSeeded.VarietyId}\",\"plantingDate\":\"{dateStr}\",\"reason\":\"Omitted current id\"}}";
        using (var resp = await SendRawJsonAsync(clientActive, HttpMethod.Post, $"/api/plants/positions/{activeSeeded.PositionId}/replacements", omittedJson))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "Plant.CurrentPlantChanged");
        }

        // (b) active plant X, client sends random GUID Y + well-formed 8-byte token
        var wrongIdPayload = new
        {
            currentPlantId = Guid.NewGuid(),
            varietyId = activeSeeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Wrong current plant id",
            rowVersion = _primaryStaleToken
        };
        using (var resp = await clientActive.PostAsJsonAsync($"/api/plants/positions/{activeSeeded.PositionId}/replacements", wrongIdPayload))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "Plant.CurrentPlantChanged");
        }

        // (c) ended plant position, client sends non-null currentPlantId + well-formed 8-byte token
        var nonNullForEndedPayload = new
        {
            currentPlantId = endedSeeded.PlantId,
            varietyId = endedSeeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Stale active assumption on ended plant",
            rowVersion = _primaryStaleToken
        };
        using (var resp = await clientEnded.PostAsJsonAsync($"/api/plants/positions/{endedSeeded.PositionId}/replacements", nonNullForEndedPayload))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "Plant.CurrentPlantChanged");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Plants.AsNoTracking().CountAsync(p => p.PlantPositionId == activeSeeded.PositionId), Is.EqualTo(1));
        Assert.That(await db.Plants.AsNoTracking().CountAsync(p => p.PlantPositionId == endedSeeded.PositionId), Is.EqualTo(1));
    }

    [Test]
    public async Task IT_RPL_018_Replace_StaleRowVersionWithDynamicFallback_Returns409ConcurrencyConflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var detail = await client.GetFromJsonAsync<PlantDetailResponse>($"/api/plants/{seeded.PlantId}", _jsonOptions);
        Assert.That(detail, Is.Not.Null);
        var liveBytes = detail!.RowVersion;
        var staleToken = SelectDistinctStaleToken(liveBytes);

        var payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = newVarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Stale replacement",
            rowVersion = staleToken
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(1));
        Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(plants[0].RowVersion.SequenceEqual(liveBytes), Is.True);
    }

    [Test]
    public async Task IT_RPL_019_Replace_RowVersionWithSurroundingWhitespace_Returns201AndCommits()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);

        using var client = CreateAuthorizedClient(_factory, owner.Token);
        var payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = newVarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Whitespace-padded valid token",
            rowVersion = $"  {liveToken}  "
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await response.Content.ReadFromJsonAsync<ReplacePlantResponse>(_jsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/plants/{dto!.Id}"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var newPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == dto.Id);
        Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
        Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(seeded.PlantId));

        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Plant" && (h.EntityId == seeded.PlantId || h.EntityId == newPlant.Id))
            .ToListAsync();
        Assert.That(histories, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task IT_RPL_021_Replace_RouteConstraintModelBindingAndMediaType_ReturnExactErrors()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var client = CreateAuthorizedClient(_factory, owner.Token);

        // (a) non-Guid positionId
        var dummyBody = new { currentPlantId = (Guid?)null, varietyId = seeded.VarietyId, plantingDate = PlantSpatialSeeder.VietnamToday() };
        using (var resp = await client.PostAsJsonAsync("/api/plants/positions/not-a-guid/replacements", dummyBody))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.NotFound, "Common.EndpointNotFound");
        }

        // (b) malformed JSON syntax
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/positions/{seeded.PositionId}/replacements", "{bad"))
        {
            using var doc = await AssertValidationProblemAsync(resp);
            AssertContainsValidationError(doc.RootElement, string.Empty, "Common.InvalidJsonFormat");
        }

        // (c) invalid input property type
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, $"/api/plants/positions/{seeded.PositionId}/replacements", "{\"plantingDate\": \"not-a-date\"}"))
        {
            using var doc = await AssertValidationProblemAsync(resp);
            AssertContainsValidationError(doc.RootElement, "plantingDate", "Common.InvalidInputType");
        }

        // (d) unsupported media type text/plain
        using var plainContent = new StringContent("{}", Encoding.UTF8, "text/plain");
        using (var resp = await client.PostAsync($"/api/plants/positions/{seeded.PositionId}/replacements", plainContent))
        {
            await AssertProblemDetailsAsync(resp, HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
        }
    }

    [Test]
    public async Task IT_RPL_026_Replace_DeterministicSaveRaceOnActivePlant_Winner201Loser409ConcurrencyConflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var variety1 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var variety2 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var liveToken = await GetPlantRowVersionBase64Async(seeded.PlantId);
        var today = PlantSpatialSeeder.VietnamToday();

        using var barrier = new PositionSaveRaceBarrierInterceptor(seeded.PositionId, expectedParticipants: 2);
        using var raceFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(barrier);
            });
        });

        using var client1 = CreateAuthorizedClient(raceFactory, owner.Token);
        using var client2 = CreateAuthorizedClient(raceFactory, owner.Token);

        var req1 = client1.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", new
        {
            currentPlantId = seeded.PlantId,
            varietyId = variety1,
            plantingDate = today,
            reason = "Concurrent active replace 1",
            rowVersion = liveToken
        });
        var req2 = client2.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", new
        {
            currentPlantId = seeded.PlantId,
            varietyId = variety2,
            plantingDate = today,
            reason = "Concurrent active replace 2",
            rowVersion = liveToken
        });

        var responses = await Task.WhenAll(req1, req2);
        using var r1 = responses[0];
        using var r2 = responses[1];

        var winner = r1.StatusCode == HttpStatusCode.Created ? r1 : r2;
        var loser = r1.StatusCode == HttpStatusCode.Created ? r2 : r1;

        Assert.That(winner.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(winner.Headers.Location, Is.Not.Null);
        await AssertProblemDetailsAsync(loser, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(2));
        Assert.That(plants.Count(p => p.LifecycleStatus == PlantLifecycleStatus.Active), Is.EqualTo(1));
        Assert.That(plants.Count(p => p.LifecycleStatus == PlantLifecycleStatus.Removed), Is.EqualTo(1));

        var plantIds = plants.Select(p => p.Id).ToHashSet();
        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Plant" && plantIds.Contains(h.EntityId))
            .ToListAsync();
        Assert.That(histories, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task IT_RPL_027_Replace_DeterministicSaveRaceOnEndedPlant_Winner201Loser409UniqueConstraintViolation()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        var variety1 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var variety2 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var today = PlantSpatialSeeder.VietnamToday();

        using var barrier = new PositionSaveRaceBarrierInterceptor(seeded.PositionId, expectedParticipants: 2);
        using var raceFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(barrier);
            });
        });

        using var client1 = CreateAuthorizedClient(raceFactory, owner.Token);
        using var client2 = CreateAuthorizedClient(raceFactory, owner.Token);

        var req1 = client1.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", new
        {
            currentPlantId = (Guid?)null,
            varietyId = variety1,
            plantingDate = today,
            reason = (string?)null,
            rowVersion = (string?)null
        });
        var req2 = client2.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", new
        {
            currentPlantId = (Guid?)null,
            varietyId = variety2,
            plantingDate = today,
            reason = (string?)null,
            rowVersion = (string?)null
        });

        var responses = await Task.WhenAll(req1, req2);
        using var r1 = responses[0];
        using var r2 = responses[1];

        var winner = r1.StatusCode == HttpStatusCode.Created ? r1 : r2;
        var loser = r1.StatusCode == HttpStatusCode.Created ? r2 : r1;

        Assert.That(winner.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        // Strict SPEC section 11.3 oracle; UnitOfWork.cs currently maps UQ_Plants_ActivePlant_Per_Position to Plant.ActivePlantAlreadyExistsAtPosition.
        await AssertProblemDetailsAsync(loser, HttpStatusCode.Conflict, "Common.UniqueConstraintViolation");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(2));
        Assert.That(plants.Count(p => p.LifecycleStatus == PlantLifecycleStatus.Active), Is.EqualTo(1));
        Assert.That(plants.Count(p => p.LifecycleStatus == PlantLifecycleStatus.Removed), Is.EqualTo(1));

        var plantIds = plants.Select(p => p.Id).ToHashSet();
        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Plant" && plantIds.Contains(h.EntityId))
            .ToListAsync();
        Assert.That(histories, Has.Count.EqualTo(1));
        Assert.That(histories[0].Action, Is.EqualTo("Create"));
    }

    [Test]
    public async Task IT_RPL_028_Replace_TransactionFaultBeforeCommit_Returns500AndRollsBackAtomically()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var preBytes = await GetPlantRowVersionBytesAsync(seeded.PlantId);

        var commandInterceptor = new PlantInformationTestInterceptor { SimulateAuditFailure = true };
        var txInterceptor = new PlantInformationTransactionInterceptor(commandInterceptor);

        using var isolatedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(commandInterceptor);
                services.AddSingleton<IInterceptor>(txInterceptor);
            });
        });

        using var client = CreateAuthorizedClient(isolatedFactory, owner.Token);
        var payload = new
        {
            currentPlantId = seeded.PlantId,
            varietyId = newVarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday(),
            reason = "Fault rollback on replace",
            rowVersion = Convert.ToBase64String(preBytes)
        };
        using var response = await client.PostAsJsonAsync($"/api/plants/positions/{seeded.PositionId}/replacements", payload);

        await AssertProblemDetailsAsync(response, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(commandInterceptor.AtLeastOneWriteCompleted, Is.True);
        Assert.That(commandInterceptor.FaultTriggeredBeforeCommit, Is.True);
        Assert.That(txInterceptor.RolledBackInvoked || txInterceptor.FailedInvoked, Is.True);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.That(plants, Has.Count.EqualTo(1));
        Assert.That(plants[0].Id, Is.EqualTo(seeded.PlantId));
        Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        Assert.That(plants[0].RowVersion.SequenceEqual(preBytes), Is.True);

        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Plant" && h.EntityId == seeded.PlantId)
            .ToListAsync();
        Assert.That(histories, Is.Empty);
    }

    #endregion

    #region VLC Core Parity Gaps (IT-VLC-001 to IT-VLC-021)

    [Test]
    public async Task IT_VLC_001_Create_ValidOutOfOrderTree_Returns201MatchesGetAndFullSqlTree()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("Mango");
        var effectiveDate = new DateOnly(2026, 1, 1);
        var payloadJson = BuildMangoTreePostJson(fx.VarietyId, effectiveDate, fx.InventoryItemId);

        using var client = CreateAuthorizedClient(_factory, fx.CoopToken);
        using var response = await SendRawJsonAsync(client, HttpMethod.Post, "/api/variety-lifecycles", payloadJson);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(_jsonOptions);
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.Id, Is.Not.EqualTo(Guid.Empty));
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/variety-lifecycles/{created.Id}"));
        Assert.That(created.VarietyId, Is.EqualTo(fx.VarietyId));
        Assert.That(created.Version, Is.EqualTo(1));
        Assert.That(created.IsCurrent, Is.True);
        Assert.That(created.EffectiveDate, Is.EqualTo(effectiveDate));
        var rvBytes = Convert.FromBase64String(created.RowVersion);
        Assert.That(rvBytes.Length, Is.EqualTo(8));

        var detail = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{created.Id}", _jsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.Id, Is.EqualTo(created.Id));
        Assert.That(detail.RowVersion, Is.EqualTo(created.RowVersion));
        Assert.That(detail.Version, Is.EqualTo(1));
        Assert.That(detail.EffectiveDate, Is.EqualTo(effectiveDate));
        Assert.That(detail.Stages, Has.Count.EqualTo(2));
        Assert.That(detail.Stages[0].StageOrder, Is.EqualTo(10));
        Assert.That(detail.Stages[0].StageName, Is.EqualTo("Young tree"));
        Assert.That(detail.Stages[0].SeasonalStages, Is.Empty);
        Assert.That(detail.Stages[1].StageOrder, Is.EqualTo(30));
        Assert.That(detail.Stages[1].StageName, Is.EqualTo("Productive tree"));
        Assert.That(detail.Stages[1].SeasonalStages, Has.Count.EqualTo(2));
        Assert.That(detail.Stages[1].SeasonalStages[0].StageOrder, Is.EqualTo(10));
        Assert.That(detail.Stages[1].SeasonalStages[0].StageName, Is.EqualTo("Vegetative"));
        Assert.That(detail.Stages[1].SeasonalStages[1].StageOrder, Is.EqualTo(20));
        Assert.That(detail.Stages[1].SeasonalStages[1].StageName, Is.EqualTo("Harvest"));
        Assert.That(detail.Stages[1].SeasonalStages[1].CareActions, Is.Empty);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sqlRoot = await db.VarietyLifecycles.AsNoTracking()
            .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
            .SingleAsync(l => l.Id == created.Id);

        Assert.That(sqlRoot.VarietyId, Is.EqualTo(fx.VarietyId));
        Assert.That(sqlRoot.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
        Assert.That(sqlRoot.RowVersion.SequenceEqual(rvBytes), Is.True);

        var sortedStages = sqlRoot.Stages.OrderBy(s => s.StageOrder).ToList();
        Assert.That(sortedStages, Has.Count.EqualTo(2));
        Assert.That(sortedStages[0].StageOrder, Is.EqualTo(10));
        Assert.That(sortedStages[1].StageOrder, Is.EqualTo(30));
        Assert.That(sortedStages[0].SeasonalStages, Is.Empty);

        var sortedSeasonal = sortedStages[1].SeasonalStages.OrderBy(ss => ss.StageOrder).ToList();
        Assert.That(sortedSeasonal, Has.Count.EqualTo(2));
        Assert.That(sortedSeasonal[0].StageOrder, Is.EqualTo(10));
        Assert.That(sortedSeasonal[1].StageOrder, Is.EqualTo(20));
        Assert.That(sortedSeasonal[1].CareActions, Is.Empty);

        var watering = sortedSeasonal[0].CareActions.Single(ca => ca.CareType == "Watering");
        Assert.That(watering.Recurrence, Is.EqualTo(CareActionRecurrence.Recurring));
        Assert.That(watering.CycleIntervalDays, Is.EqualTo(7));
        Assert.That(watering.Milestone, Is.Null);
        Assert.That(watering.DefaultInputProductId, Is.EqualTo(fx.InventoryItemId));
        Assert.That(watering.DefaultQuantity, Is.EqualTo(2.5000m));

        var pruning = sortedSeasonal[0].CareActions.Single(ca => ca.CareType == "Pruning");
        Assert.That(pruning.Recurrence, Is.EqualTo(CareActionRecurrence.OneTime));
        Assert.That(pruning.CycleIntervalDays, Is.Null);
        Assert.That(pruning.Milestone, Is.EqualTo("Day 14"));
        Assert.That(pruning.DefaultInputProductId, Is.Null);
        Assert.That(pruning.DefaultQuantity, Is.Null);

        var audits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "VarietyLifecycle" && h.EntityId == created.Id)
            .ToListAsync();
        Assert.That(audits, Has.Count.EqualTo(1));
        Assert.That(audits[0].Action, Is.EqualTo("Create"));
        Assert.That(audits[0].ChangedBy, Is.EqualTo(fx.CoopRep.UserId));
        Assert.That(audits[0].ActorType, Is.EqualTo(ActorType.User));
        Assert.That(audits[0].ChangedAt, Is.GreaterThan(DateTimeOffset.UtcNow.AddMinutes(-5)));
        Assert.That(audits[0].NewValues, Is.Not.Null);
        using var newValsDoc = JsonDocument.Parse(audits[0].NewValues!);
        Assert.That(newValsDoc.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(1));
        Assert.That(newValsDoc.RootElement.GetProperty("effectiveDate").GetString(), Is.EqualTo("2026-01-01"));
    }

    [Test]
    public async Task IT_VLC_002_Create_DuplicateActiveLifecycle_Returns409AndWritesNothing()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("Mango");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var beforeSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);

        using var client = CreateAuthorizedClient(_factory, fx.CoopToken);
        var payloadJson = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 2, 1), fx.InventoryItemId);
        using var response = await SendRawJsonAsync(client, HttpMethod.Post, "/api/variety-lifecycles", payloadJson);

        await AssertProblemDetailsAsync(response, HttpStatusCode.Conflict, "VarietyLifecycle.ActiveLifecycleAlreadyExists");

        var afterSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(beforeSnapshot, afterSnapshot, $"Duplicate create must leave v1 ({v1.Id}) intact");
    }

    [Test]
    public async Task IT_VLC_003_Update_SequentialVersionsAndNullReasonChain_CommitTokensAndAudits()
    {
        // Chain 1: V1 -> V2 (trimmed reason) -> V3
        var fx1 = await SeedVarietyLifecycleFixtureAsync("Mango");
        var v1 = await CreateLifecycleViaApiAsync(
            fx1.CoopToken, fx1.VarietyId, new DateOnly(2026, 1, 1), fx1.InventoryItemId, productCare: _fertilizingCare);
        await AssertRootTokenMatchesSqlAsync(v1.Id, v1.RowVersion);

        var v2 = await UpdateLifecycleViaApiAsync(
            fx1.CoopToken,
            v1.Id,
            v1.RowVersion,
            new DateOnly(2026, 6, 1),
            "  Improve productive care  ",
            BuildReplacementTreeJson("Improved productive tree", "Improved vegetative", fx1.InventoryItemId, _fertilizingCare));
        Assert.That(v2.Version, Is.EqualTo(2));
        Assert.That(v2.EffectiveDate, Is.EqualTo(new DateOnly(2026, 6, 1)));
        Assert.That(v2.IsCurrent, Is.True);
        await AssertRootTokenMatchesSqlAsync(v2.Id, v2.RowVersion);

        var v3 = await UpdateLifecycleViaApiAsync(
            fx1.CoopToken,
            v2.Id,
            v2.RowVersion,
            new DateOnly(2026, 11, 1),
            "Further adjustment",
            BuildReplacementTreeJson("Improved productive tree", "Improved vegetative", fx1.InventoryItemId, _fertilizingCare));
        Assert.That(v3.Version, Is.EqualTo(3));
        Assert.That(v3.EffectiveDate, Is.EqualTo(new DateOnly(2026, 11, 1)));
        Assert.That(v3.IsCurrent, Is.True);
        await AssertRootTokenMatchesSqlAsync(v3.Id, v3.RowVersion);

        // Chain 2: isolated V1 -> V2 with explicit null reason
        var fx2 = await SeedVarietyLifecycleFixtureAsync("MangoNullReason");
        var c2V1 = await CreateLifecycleViaApiAsync(
            fx2.CoopToken, fx2.VarietyId, new DateOnly(2026, 1, 1), fx2.InventoryItemId, productCare: _fertilizingCare);
        var c2V2 = await UpdateLifecycleViaApiAsync(
            fx2.CoopToken,
            c2V1.Id,
            c2V1.RowVersion,
            new DateOnly(2026, 5, 1),
            null,
            BuildReplacementTreeJson("Improved productive tree", "Improved vegetative", fx2.InventoryItemId, _fertilizingCare));
        Assert.That(c2V2.Version, Is.EqualTo(2));
        Assert.That(c2V2.IsCurrent, Is.True);
        await AssertRootTokenMatchesSqlAsync(c2V2.Id, c2V2.RowVersion);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var roots1 = await db.VarietyLifecycles.AsNoTracking()
            .Where(l => l.VarietyId == fx1.VarietyId)
            .OrderBy(l => l.Version)
            .ToListAsync();
        Assert.That(roots1, Has.Count.EqualTo(3));
        Assert.That((roots1[0].Version, roots1[0].IsCurrent), Is.EqualTo((1, false)));
        Assert.That((roots1[1].Version, roots1[1].IsCurrent), Is.EqualTo((2, false)));
        Assert.That((roots1[2].Version, roots1[2].IsCurrent), Is.EqualTo((3, true)));

        var v2Audit = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "VarietyLifecycle" && h.EntityId == v2.Id && h.Action == "Update");
        Assert.That(v2Audit.Reason, Is.EqualTo("Improve productive care"));
        Assert.That(v2Audit.ChangedBy, Is.EqualTo(fx1.CoopRep.UserId));
        Assert.That(v2Audit.ActorType, Is.EqualTo(ActorType.User));
        using (var oldDoc = JsonDocument.Parse(v2Audit.OldValues!))
        using (var newDoc = JsonDocument.Parse(v2Audit.NewValues!))
        {
            Assert.That(oldDoc.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(1));
            Assert.That(oldDoc.RootElement.GetProperty("effectiveDate").GetString(), Is.EqualTo("2026-01-01"));
            Assert.That(newDoc.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(2));
            Assert.That(newDoc.RootElement.GetProperty("effectiveDate").GetString(), Is.EqualTo("2026-06-01"));
        }

        var c2Roots = await db.VarietyLifecycles.AsNoTracking()
            .Where(l => l.VarietyId == fx2.VarietyId)
            .OrderBy(l => l.Version)
            .ToListAsync();
        Assert.That(c2Roots, Has.Count.EqualTo(2));
        Assert.That((c2Roots[0].Version, c2Roots[0].IsCurrent), Is.EqualTo((1, false)));
        Assert.That((c2Roots[1].Version, c2Roots[1].IsCurrent), Is.EqualTo((2, true)));
        var c2V2Audit = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "VarietyLifecycle" && h.EntityId == c2V2.Id && h.Action == "Update");
        Assert.That(c2V2Audit.Reason, Is.EqualTo("Protocol update"));
    }

    [Test]
    public async Task IT_VLC_004_Update_ReplacingReferencedSeasonalStage_PreservesV1AndCropSeasonPlanReferences()
    {
        var fx = await SeedVarietyLifecycleWithZoneAndPlantAsync();
        var v1Created = await CreateLifecycleViaApiAsync(
            fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId, productCare: _sprayingCare);

        using var client = CreateAuthorizedClient(_factory, fx.Owner.Token);
        var v1Detail = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{v1Created.Id}", _jsonOptions);
        Assert.That(v1Detail, Is.Not.Null);

        var productiveStage = v1Detail!.Stages.Single(s => s.StageName == "Productive tree");
        var vegetativeStage = productiveStage.SeasonalStages.Single(ss => ss.StageName == "Vegetative");
        var pruningAction = vegetativeStage.CareActions.Single(ca => ca.CareType == "Pruning");

        var createSeasonCmd = new CreateCropSeasonCommand(
            fx.OrchardId,
            fx.ZoneId,
            fx.VarietyId,
            productiveStage.Id,
            v1Created.Id,
            vegetativeStage.Id,
            "Reference season",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31));
        using var seasonResp = await client.PostAsJsonAsync("/api/crop-seasons", createSeasonCmd);
        Assert.That(seasonResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var seasonDto = await seasonResp.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(_jsonOptions);
        Assert.That(seasonDto, Is.Not.Null);

        var applyPlanReq = new ApplySeasonalCarePlanRequest
        {
            RowVersion = seasonDto!.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly> { [pruningAction.Id] = new DateOnly(2026, 1, 14) }
        };
        using var planResp = await client.PostAsJsonAsync($"/api/crop-seasons/{seasonDto.Id}/care-plan", applyPlanReq);
        Assert.That(planResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var planDto = await planResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(_jsonOptions);
        Assert.That(planDto, Is.Not.Null);

        // Update lifecycle removing Vegetative seasonal stage
        var v2 = await UpdateLifecycleViaApiAsync(
            fx.CoopToken,
            v1Created.Id,
            v1Detail.RowVersion,
            new DateOnly(2026, 6, 1),
            "Replace vegetative stage",
            BuildReplacementTreeJson("Productive tree v2", "FruitSet", fx.InventoryItemId, _sprayingCare));
        Assert.That(v2.Version, Is.EqualTo(2));
        Assert.That(v2.IsCurrent, Is.True);

        var v1AfterGet = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{v1Created.Id}", _jsonOptions);
        Assert.That(v1AfterGet, Is.Not.Null);
        Assert.That(v1AfterGet!.IsCurrent, Is.False);
        Assert.That(v1AfterGet.Stages.Single(s => s.Id == productiveStage.Id).SeasonalStages.Any(ss => ss.Id == vegetativeStage.Id), Is.True);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sqlV2 = await db.VarietyLifecycles.AsNoTracking()
            .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages)
            .SingleAsync(l => l.Id == v2.Id);
        Assert.That(sqlV2.Stages.Select(s => s.Id), Does.Not.Contain(productiveStage.Id));
        Assert.That(sqlV2.Stages.SelectMany(s => s.SeasonalStages).Select(ss => ss.Id), Does.Not.Contain(vegetativeStage.Id));

        var sqlSeason = await db.CropSeasons.AsNoTracking()
            .Include(cs => cs.CarePlan)
            .Include(cs => cs.Stages).ThenInclude(css => css.ExpectedCares)
            .SingleAsync(cs => cs.Id == seasonDto.Id);
        Assert.That(sqlSeason.BaselineLifecycleId, Is.EqualTo(v1Created.Id));
        Assert.That(sqlSeason.CurrentLifecycleStageId, Is.EqualTo(productiveStage.Id));
        Assert.That(sqlSeason.InitialSeasonalStageId, Is.EqualTo(vegetativeStage.Id));
        Assert.That(sqlSeason.CarePlan, Is.Not.Null);
        Assert.That(sqlSeason.CarePlan!.Id, Is.EqualTo(planDto!.PlanId));
        Assert.That(sqlSeason.CarePlan.AppliedLifecycleVersion, Is.EqualTo(1));
        Assert.That(sqlSeason.Stages.Select(s => s.SeasonalStageId), Does.Contain(vegetativeStage.Id));
        var activeSeasonStage = sqlSeason.Stages.Single(s => s.SeasonalStageId == vegetativeStage.Id);
        Assert.That(activeSeasonStage.ExpectedCares.Single(ec => ec.CareActionId == pruningAction.Id).ExpectedDate, Is.EqualTo(new DateOnly(2026, 1, 14)));
    }

    [Test]
    public async Task IT_VLC_005_Update_HistoricalVersionEvenWithFreshToken_Returns409AndWritesNothing()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("Mango");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        _ = await UpdateLifecycleViaApiAsync(
            fx.CoopToken,
            v1.Id,
            v1.RowVersion,
            new DateOnly(2026, 6, 1),
            "Advance to V2",
            BuildReplacementTreeJson("Productive V2", "Vegetative V2", fx.InventoryItemId));

        using var client = CreateAuthorizedClient(_factory, fx.CoopToken);
        var freshHistoricalV1 = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{v1.Id}", _jsonOptions);
        Assert.That(freshHistoricalV1, Is.Not.Null);
        Assert.That(freshHistoricalV1!.IsCurrent, Is.False);

        var beforeSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        var putJson = BuildLifecyclePutJson(
            new DateOnly(2026, 9, 1),
            freshHistoricalV1.RowVersion,
            "Attempt branching from V1",
            BuildReplacementTreeJson("Rogue V3", "Rogue seasonal", fx.InventoryItemId));
        using var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", putJson);

        await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "VarietyLifecycle.CannotUpdateHistoricalVersion");

        var afterSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(beforeSnapshot, afterSnapshot, "Historical version update attempt must not write");
    }

    [Test]
    public async Task IT_VLC_006_Update_StaleEightByteToken_Returns409ConcurrencyConflictNot400()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("Mango");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var beforeSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);

        var allNinesToken = Convert.ToBase64String([9, 9, 9, 9, 9, 9, 9, 9]);
        Assert.That(allNinesToken, Is.Not.EqualTo(v1.RowVersion));

        using var client = CreateAuthorizedClient(_factory, fx.CoopToken);
        var putJson = BuildLifecyclePutJson(
            new DateOnly(2026, 6, 1),
            allNinesToken,
            "Stale 8-byte token",
            BuildReplacementTreeJson("Updated stage", "Updated seasonal", fx.InventoryItemId));
        using var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", putJson);

        await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var afterSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(beforeSnapshot, afterSnapshot, "Stale token conflict must leave DB unchanged");
    }

    [Test]
    public async Task IT_VLC_007_Update_EffectiveDateBoundary_RejectsPreceding400AndAcceptsEqual200()
    {
        var fx1 = await SeedVarietyLifecycleFixtureAsync("MangoPreceding");
        var v1Bad = await CreateLifecycleViaApiAsync(fx1.CoopToken, fx1.VarietyId, new DateOnly(2026, 1, 1), fx1.InventoryItemId);
        var beforeBad = await CaptureLifecycleSnapshotAsync(fx1.OrchardId, fx1.VarietyId);

        using (var client1 = CreateAuthorizedClient(_factory, fx1.CoopToken))
        {
            var precedingJson = BuildLifecyclePutJson(
                new DateOnly(2025, 12, 31),
                v1Bad.RowVersion,
                "One day earlier",
                BuildReplacementTreeJson("Stage", "Seasonal", fx1.InventoryItemId));
            using var resp = await SendRawJsonAsync(client1, HttpMethod.Put, $"/api/variety-lifecycles/{v1Bad.Id}", precedingJson);
            await AssertProblemDetailsAsync(resp, HttpStatusCode.BadRequest, "VarietyLifecycle.EffectiveDatePrecedesCurrent");
        }

        var afterBad = await CaptureLifecycleSnapshotAsync(fx1.OrchardId, fx1.VarietyId);
        AssertSnapshotsEqual(beforeBad, afterBad, "Preceding effectiveDate must leave DB unchanged");

        var fx2 = await SeedVarietyLifecycleFixtureAsync("MangoEqualDate");
        var v1Equal = await CreateLifecycleViaApiAsync(fx2.CoopToken, fx2.VarietyId, new DateOnly(2026, 1, 1), fx2.InventoryItemId);
        var v2Equal = await UpdateLifecycleViaApiAsync(
            fx2.CoopToken,
            v1Equal.Id,
            v1Equal.RowVersion,
            new DateOnly(2026, 1, 1),
            "Same effectiveDate allowed",
            BuildReplacementTreeJson("Equal date stage", "Equal date seasonal", fx2.InventoryItemId));

        Assert.That(v2Equal.Id, Is.Not.EqualTo(v1Equal.Id));
        Assert.That(v2Equal.Version, Is.EqualTo(2));
        Assert.That(v2Equal.IsCurrent, Is.True);
        Assert.That(v2Equal.EffectiveDate, Is.EqualTo(new DateOnly(2026, 1, 1)));
        Assert.That(Convert.FromBase64String(v2Equal.RowVersion).Length, Is.EqualTo(8));
        await AssertRootTokenMatchesSqlAsync(v2Equal.Id, v2Equal.RowVersion);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sqlV1 = await db.VarietyLifecycles.AsNoTracking().SingleAsync(l => l.Id == v1Equal.Id);
        Assert.That(sqlV1.IsCurrent, Is.False);
    }

    [Test]
    public async Task IT_VLC_008_Update_RowVersionWireValidationMatrix_Returns400ValidationCodesAndWritesNothing()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoWire");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var before = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        var treeJson = BuildReplacementTreeJson("Stage", "Seasonal", fx.InventoryItemId);
        var threeByteBase64 = Convert.ToBase64String([1, 2, 3]);

        using var client = CreateAuthorizedClient(_factory, fx.CoopToken);
        const string metaFields = "\"protocolName\":\"Coop Protocol\",\"approverTechnicalTitle\":\"Agronomist\",\"approverCredentialRef\":\"CERT-01\",\"changeSummary\":\"Wire check\",";
        (string Label, string RawPutJson, string ExpectedCode, bool CheckNoInvalidCode)[] cases =
        [
            ("omitted", $"{{{metaFields}\"effectiveDate\":\"2026-06-01\",\"reason\":\"r\",\"stages\":{treeJson}}}", "VarietyLifecycle.RowVersion.Required", true),
            ("null", $"{{{metaFields}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":null,\"reason\":\"r\",\"stages\":{treeJson}}}", "VarietyLifecycle.RowVersion.Required", true),
            ("empty", $"{{{metaFields}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":\"\",\"reason\":\"r\",\"stages\":{treeJson}}}", "VarietyLifecycle.RowVersion.Required", true),
            ("whitespace", $"{{{metaFields}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":\"   \",\"reason\":\"r\",\"stages\":{treeJson}}}", "VarietyLifecycle.RowVersion.Required", true),
            ("malformed-base64", $"{{{metaFields}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":\"not-valid-base64!\",\"reason\":\"r\",\"stages\":{treeJson}}}", "VarietyLifecycle.RowVersion.Invalid", false),
            ("three-byte-base64", $"{{{metaFields}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":\"{threeByteBase64}\",\"reason\":\"r\",\"stages\":{treeJson}}}", "VarietyLifecycle.RowVersion.Invalid", false)
        ];

        foreach (var (label, json, expectedCode, checkNoInvalid) in cases)
        {
            using var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", json);
            using var doc = await AssertValidationProblemAsync(resp, label);
            AssertContainsValidationError(doc.RootElement, "rowVersion", expectedCode, label);
            if (checkNoInvalid)
            {
                AssertDoesNotContainValidationCode(doc.RootElement, "VarietyLifecycle.RowVersion.Invalid", label);
            }
        }

        var after = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(before, after, "Wire validation errors must not mutate DB");
    }

    [Test]
    public async Task IT_VLC_009_ExcludedOwner_MasksReadsAndRejectsUpdatesForExistingAndMissingIds()
    {
        var fxA = await SeedVarietyLifecycleFixtureAsync("MangoA");
        var v1A = await CreateLifecycleViaApiAsync(fxA.CoopToken, fxA.VarietyId, new DateOnly(2026, 1, 1), fxA.InventoryItemId, [fxA.OrchardId]);
        var beforeA = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);

        var fxB = await SeedVarietyLifecycleFixtureAsync("MangoB");
        var missingId = Guid.NewGuid();
        var putJson = BuildLifecyclePutJson(
            new DateOnly(2026, 6, 1),
            v1A.RowVersion,
            "Cross-tenant update",
            BuildReplacementTreeJson("Stage", "Seasonal", fxB.InventoryItemId));

        using var clientB = CreateAuthorizedClient(_factory, fxB.Owner.Token);
        Guid[] targetIds = [v1A.Id, missingId];
        foreach (var targetId in targetIds)
        {
            using (var getResp = await clientB.GetAsync($"/api/variety-lifecycles/{targetId}"))
            {
                await AssertProblemDetailsAsync(getResp, HttpStatusCode.NotFound, "VarietyLifecycle.NotFound");
            }

            using (var putResp = await SendRawJsonAsync(clientB, HttpMethod.Put, $"/api/variety-lifecycles/{targetId}", putJson))
            {
                await AssertProblemDetailsAsync(putResp, HttpStatusCode.Forbidden, "Auth.Forbidden");
            }

            using (var versResp = await clientB.GetAsync($"/api/variety-lifecycles/{targetId}/versions"))
            {
                await AssertProblemDetailsAsync(versResp, HttpStatusCode.NotFound, "VarietyLifecycle.NotFound");
            }
        }

        var afterA = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);
        AssertSnapshotsEqual(beforeA, afterA, "Foreign read/update probes must leave Protocol A untouched");
    }

    [Test]
    public async Task IT_VLC_010_CreateAndUpdate_MissingInputProduct_Return404AndWriteNothing()
    {
        var fxA = await SeedVarietyLifecycleFixtureAsync("MangoA");
        var missingProductId = Guid.NewGuid();

        using var clientA = CreateAuthorizedClient(_factory, fxA.CoopToken);

        var beforePost = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);
        {
            var postJson = BuildMangoTreePostJson(fxA.VarietyId, new DateOnly(2026, 1, 1), missingProductId);
            using var resp = await SendRawJsonAsync(clientA, HttpMethod.Post, "/api/variety-lifecycles", postJson);
            await AssertProblemDetailsAsync(resp, HttpStatusCode.NotFound, "InputProduct.NotFound");
        }

        var afterPost = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);
        AssertSnapshotsEqual(beforePost, afterPost, "Failed POST must write nothing");

        var v1 = await CreateLifecycleViaApiAsync(fxA.CoopToken, fxA.VarietyId, new DateOnly(2026, 1, 1), fxA.InventoryItemId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);
        {
            var putJson = BuildLifecyclePutJson(
                new DateOnly(2026, 6, 1),
                v1.RowVersion,
                "Invalid item on update",
                BuildReplacementTreeJson("Stage", "Seasonal", missingProductId, _fertilizingCare));
            using var resp = await SendRawJsonAsync(clientA, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", putJson);
            await AssertProblemDetailsAsync(resp, HttpStatusCode.NotFound, "InputProduct.NotFound");
        }

        var afterPut = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);
        AssertSnapshotsEqual(beforePut, afterPut, "Failed PUT must leave V1 unchanged");
    }

    [Test]
    public async Task IT_VLC_011_Detail_InputProductMetadataAndRawJsonPropertyNames_PreserveOptionalNulls()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoMeta");
        var v1 = await CreateLifecycleViaApiAsync(
            fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId, productCare: _fertilizingCare);
        var v2 = await UpdateLifecycleViaApiAsync(
            fx.CoopToken,
            v1.Id,
            v1.RowVersion,
            new DateOnly(2026, 6, 1),
            "Check metadata",
            BuildReplacementTreeJson("Productive tree", "Vegetative", fx.InventoryItemId, _fertilizingCare));

        using var client = CreateAuthorizedClient(_factory, fx.CoopToken);

        using var v2RawResp = await client.GetAsync($"/api/variety-lifecycles/{v2.Id}");
        Assert.That(v2RawResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var v2RawJson = await v2RawResp.Content.ReadAsStringAsync();
        using var v2Doc = JsonDocument.Parse(v2RawJson);
        var fertJson = v2Doc.RootElement.GetProperty("stages")[0].GetProperty("seasonalStages")[0].GetProperty("careActions")[0];
        Assert.That(fertJson.GetProperty("careType").GetString(), Is.EqualTo("Fertilizing"));
        Assert.That(fertJson.GetProperty("defaultInputProductId").GetGuid(), Is.EqualTo(fx.InventoryItemId));
        Assert.That(fertJson.GetProperty("defaultInputProductName").GetString(), Is.EqualTo(fx.ProductName));
        Assert.That(fertJson.GetProperty("defaultInputProductRegistrationCode").GetString(), Is.EqualTo(fx.ProductRegistrationCode));
        Assert.That(fertJson.GetProperty("preHarvestIntervalDays").GetInt32(), Is.EqualTo(7));
        Assert.That(fertJson.GetProperty("defaultQuantity").GetDecimal(), Is.EqualTo(3.7500m));
        Assert.That(fertJson.TryGetProperty("inventoryItemName", out _), Is.False);

        var v1Detail = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{v1.Id}", _jsonOptions);
        Assert.That(v1Detail, Is.Not.Null);
        var v1Actions = v1Detail!.Stages.SelectMany(s => s.SeasonalStages).SelectMany(ss => ss.CareActions).ToList();
        var v1ProductCare = v1Actions.Single(ca => ca.CareType == "Fertilizing");
        Assert.That(v1ProductCare.ProtocolProductBasis, Is.Not.Null.And.Not.Empty);
        Assert.That(fertJson.GetProperty("protocolProductBasis").GetString(), Is.EqualTo(v1ProductCare.ProtocolProductBasis));

        var pruningAction = v1Actions.Single(ca => ca.CareType == "Pruning");
        Assert.That(pruningAction.DefaultInputProductId, Is.Null);
        Assert.That(pruningAction.DefaultInputProductName, Is.Null);
        Assert.That(pruningAction.DefaultInputProductRegistrationCode, Is.Null);
        Assert.That(pruningAction.DefaultInputProductVietGapStatus, Is.Null);
        Assert.That(pruningAction.PreHarvestIntervalDays, Is.Null);
        Assert.That(pruningAction.DefaultQuantity, Is.Null);
    }

    [Test]
    public async Task IT_VLC_012_GetCurrentByVariety_ResolvesOwnerLatestAndReturns404WhenOnlyForeignOwnerExists()
    {
        var fxA = await SeedVarietyLifecycleFixtureAsync("MangoA");
        var v1 = await CreateLifecycleViaApiAsync(fxA.CoopToken, fxA.VarietyId, new DateOnly(2026, 1, 1), fxA.InventoryItemId, [fxA.OrchardId]);
        var v2 = await UpdateLifecycleViaApiAsync(fxA.CoopToken, v1.Id, v1.RowVersion, new DateOnly(2026, 6, 1), "v2",
            BuildReplacementTreeJson("Stage", "Seasonal", fxA.InventoryItemId), [fxA.OrchardId]);
        var v3 = await UpdateLifecycleViaApiAsync(fxA.CoopToken, v2.Id, v2.RowVersion, new DateOnly(2026, 11, 1), "v3",
            BuildReplacementTreeJson("Stage", "Seasonal", fxA.InventoryItemId), [fxA.OrchardId]);

        var fxB = await SeedVarietyLifecycleFixtureAsync("SharedNoPlanForA");
        _ = await CreateLifecycleViaApiAsync(fxB.CoopToken, fxB.VarietyId, new DateOnly(2026, 1, 1), fxB.InventoryItemId, [fxB.OrchardId]);

        using var clientA = CreateAuthorizedClient(_factory, fxA.Owner.Token);
        var currentA = await clientA.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/current?varietyId={fxA.VarietyId}", _jsonOptions);
        Assert.That(currentA, Is.Not.Null);
        Assert.That(currentA!.Id, Is.EqualTo(v3.Id));
        Assert.That(currentA.Version, Is.EqualTo(3));
        Assert.That(currentA.IsCurrent, Is.True);
        Assert.That(currentA.RowVersion, Is.EqualTo(v3.RowVersion));

        using var notOwnedResp = await clientA.GetAsync($"/api/variety-lifecycles/current?varietyId={fxB.VarietyId}");
        await AssertProblemDetailsAsync(notOwnedResp, HttpStatusCode.NotFound, "VarietyLifecycle.NotFound");
    }

    [Test]
    public async Task IT_VLC_013_GetPaged_EnforcesOrderingPaginationFilteringOwnerIsolationAndSqlOffsetFetch()
    {
        var prefix = $"000_{Guid.NewGuid():N}"[..11];
        var alphaName = $"{prefix}_Alpha";
        var betaName = $"{prefix}_Beta";
        var gammaName = $"{prefix}_Gamma";
        var fxA = await SeedVarietyLifecycleFixtureAsync(alphaName);
        var betaVarietyId = await SeedNamedVarietyAsync(betaName);
        var gammaVarietyId = await SeedNamedVarietyAsync(gammaName);
        var fxB = await SeedVarietyLifecycleFixtureAsync($"{prefix}_AExcluded");

        using var baselineClient = CreateAuthorizedClient(_factory, fxA.Owner.Token);
        var baseline = await baselineClient.GetFromJsonAsync<PaginatedList<VarietyLifecycleSummaryResponse>>(
            "/api/variety-lifecycles?pageNumber=1&pageSize=2", _jsonOptions);
        Assert.That(baseline, Is.Not.Null);
        var sharedCount = baseline!.Metadata.TotalCount;
        var expectedTotalCount = sharedCount + 3;
        var expectedTotalPages = (expectedTotalCount + 1) / 2;

        // Each of Alpha/Beta/Gamma gets V1 -> V2 designated to fxA.OrchardId so only current V2s should appear
        Guid[] varietyIds = [fxA.VarietyId, betaVarietyId, gammaVarietyId];
        foreach (var vid in varietyIds)
        {
            var v1 = await CreateLifecycleViaApiAsync(fxA.CoopToken, vid, new DateOnly(2026, 1, 1), fxA.InventoryItemId, [fxA.OrchardId]);
            _ = await UpdateLifecycleViaApiAsync(fxA.CoopToken, v1.Id, v1.RowVersion, new DateOnly(2026, 6, 1), "Advance",
                BuildReplacementTreeJson("Stage", "Seasonal", fxA.InventoryItemId), [fxA.OrchardId]);
        }

        _ = await CreateLifecycleViaApiAsync(fxB.CoopToken, fxB.VarietyId, new DateOnly(2026, 1, 1), fxB.InventoryItemId, [fxB.OrchardId]);

        var sqlCapture = new SqlCaptureInterceptor();
        using var isolatedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(sqlCapture);
            });
        });

        using var clientA = CreateAuthorizedClient(isolatedFactory, fxA.Owner.Token);

        var page1 = await clientA.GetFromJsonAsync<PaginatedList<VarietyLifecycleSummaryResponse>>("/api/variety-lifecycles?pageNumber=1&pageSize=2", _jsonOptions);
        Assert.That(page1, Is.Not.Null);
        Assert.That(page1!.Metadata.TotalCount, Is.EqualTo(expectedTotalCount));
        Assert.That(page1.Metadata.TotalPages, Is.EqualTo(expectedTotalPages));
        Assert.That(page1.Metadata.PageSize, Is.EqualTo(2));
        Assert.That(page1.Metadata.HasPreviousPage, Is.False);
        Assert.That(page1.Metadata.HasNextPage, Is.True);
        Assert.That(page1.Items, Has.Count.EqualTo(2));
        Assert.That(page1.Items[0].VarietyName, Is.EqualTo(alphaName));
        Assert.That(page1.Items[1].VarietyName, Is.EqualTo(betaName));
        Assert.That(page1.Items.All(i => i.CurrentVersion == 2 && i.StageCount == 1 && Convert.FromBase64String(i.RowVersion).Length == 8), Is.True);

        var lifecycleSqls = sqlCapture.CapturedSelects
            .Where(s => s.Contains("VarietyLifecycles", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.That(lifecycleSqls.Any(s =>
            s.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) &&
            s.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
            s.Contains("FETCH", StringComparison.OrdinalIgnoreCase)), Is.True);
        Assert.That(lifecycleSqls.All(s => !s.Contains("SELECT *", StringComparison.OrdinalIgnoreCase)), Is.True);

        var page2 = await clientA.GetFromJsonAsync<PaginatedList<VarietyLifecycleSummaryResponse>>("/api/variety-lifecycles?pageNumber=2&pageSize=2", _jsonOptions);
        Assert.That(page2, Is.Not.Null);
        Assert.That(page2!.Metadata.HasPreviousPage, Is.True);
        Assert.That(page2.Metadata.HasNextPage, Is.EqualTo(expectedTotalPages > 2));
        Assert.That(page2.Items, Has.Count.EqualTo(Math.Min(2, expectedTotalCount - 2)));
        Assert.That(page2.Items[0].VarietyName, Is.EqualTo(gammaName));
        Assert.That(page2.Items[0].CurrentVersion, Is.EqualTo(2));

        var betaFiltered = await clientA.GetFromJsonAsync<PaginatedList<VarietyLifecycleSummaryResponse>>($"/api/variety-lifecycles?varietyId={betaVarietyId}", _jsonOptions);
        Assert.That(betaFiltered, Is.Not.Null);
        Assert.That(betaFiltered!.Items, Has.Count.EqualTo(1));
        Assert.That(betaFiltered.Items[0].VarietyId, Is.EqualTo(betaVarietyId));

        var emptyFiltered = await clientA.GetFromJsonAsync<PaginatedList<VarietyLifecycleSummaryResponse>>($"/api/variety-lifecycles?varietyId={fxB.VarietyId}", _jsonOptions);
        Assert.That(emptyFiltered, Is.Not.Null);
        Assert.That(emptyFiltered!.Metadata.TotalCount, Is.EqualTo(0));
        Assert.That(emptyFiltered.Items, Is.Empty);
    }

    [Test]
    public async Task IT_VLC_014_GetVersions_CurrentOrHistoricalId_ReturnsDescendingChainWithAuditCreatedAt()
    {
        var fxA = await SeedVarietyLifecycleFixtureAsync("MangoVersions");
        var v1 = await CreateLifecycleViaApiAsync(fxA.CoopToken, fxA.VarietyId, new DateOnly(2026, 1, 1), fxA.InventoryItemId);
        var v2 = await UpdateLifecycleViaApiAsync(fxA.CoopToken, v1.Id, v1.RowVersion, new DateOnly(2026, 6, 1), "v2",
            BuildReplacementTreeJson("Stage", "Seasonal", fxA.InventoryItemId));
        var v3 = await UpdateLifecycleViaApiAsync(fxA.CoopToken, v2.Id, v2.RowVersion, new DateOnly(2026, 11, 1), "v3",
            BuildReplacementTreeJson("Stage", "Seasonal", fxA.InventoryItemId));

        // Unrelated chain on different variety to prove chain isolation
        var otherVariety = await SeedNamedVarietyAsync($"Other_{Guid.NewGuid():N}");
        _ = await CreateLifecycleViaApiAsync(fxA.CoopToken, otherVariety, new DateOnly(2026, 2, 1), fxA.InventoryItemId);
        var fxB = await SeedVarietyLifecycleFixtureAsync("OtherOwnerVersions");
        _ = await CreateLifecycleViaApiAsync(fxB.CoopToken, fxB.VarietyId, new DateOnly(2026, 3, 1), fxB.InventoryItemId);

        Dictionary<Guid, DateTimeOffset> expectedAuditTimes;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [v1.Id, v2.Id, v3.Id];
            expectedAuditTimes = await db.ChangeHistories.AsNoTracking()
                .Where(h => h.EntityType == "VarietyLifecycle" && ids.Contains(h.EntityId))
                .ToDictionaryAsync(h => h.EntityId, h => h.ChangedAt);
        }

        var before = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);
        using var clientA = CreateAuthorizedClient(_factory, fxA.Token);
        var fromCurrent = await clientA.GetFromJsonAsync<List<VarietyLifecycleVersionResponse>>($"/api/variety-lifecycles/{v3.Id}/versions", _jsonOptions);
        var fromHistorical = await clientA.GetFromJsonAsync<List<VarietyLifecycleVersionResponse>>($"/api/variety-lifecycles/{v1.Id}/versions", _jsonOptions);

        Assert.That(fromCurrent, Is.Not.Null);
        Assert.That(fromHistorical, Is.Not.Null);
        Assert.That(fromHistorical, Is.EqualTo(fromCurrent));
        Assert.That(fromCurrent!, Has.Count.EqualTo(3));

        Assert.That((fromCurrent[0].Id, fromCurrent[0].Version, fromCurrent[0].IsCurrent, fromCurrent[0].EffectiveDate), Is.EqualTo((v3.Id, 3, true, new DateOnly(2026, 11, 1))));
        Assert.That((fromCurrent[1].Id, fromCurrent[1].Version, fromCurrent[1].IsCurrent, fromCurrent[1].EffectiveDate), Is.EqualTo((v2.Id, 2, false, new DateOnly(2026, 6, 1))));
        Assert.That((fromCurrent[2].Id, fromCurrent[2].Version, fromCurrent[2].IsCurrent, fromCurrent[2].EffectiveDate), Is.EqualTo((v1.Id, 1, false, new DateOnly(2026, 1, 1))));

        foreach (var item in fromCurrent)
        {
            Assert.That(item.CreatedAt, Is.EqualTo(expectedAuditTimes[item.Id]));
        }

        var after = await CaptureLifecycleSnapshotAsync(fxA.OrchardId, fxA.VarietyId);
        AssertSnapshotsEqual(before, after, "Version history GET must not mutate DB");
    }

    [Test]
    public async Task IT_VLC_015_AllLifecycleEndpoints_AnonymousAndInvalidBearer_Return401AuthUnauthorized()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoAuth401");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var before = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);

        var postJson = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var putJson = BuildLifecyclePutJson(new DateOnly(2026, 6, 1), v1.RowVersion, "r",
            BuildReplacementTreeJson("Stage", "Seasonal", fx.InventoryItemId));

        var endpoints = BuildLifecycleRequests(v1.Id, fx.VarietyId, fx.OrchardId, postJson, putJson);
        foreach (var authMode in _authModes)
        {
            foreach (var ep in endpoints)
            {
                using var client = _factory.CreateClient();
                if (authMode == "invalid-bearer")
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.valid.jwt.token");
                }

                using var msg = ep.BuildRequest();
                using var resp = await client.SendAsync(msg);
                await AssertProblemDetailsAsync(resp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            }
        }

        var after = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(before, after, "401 probes must not mutate DB");
    }

    [Test]
    public async Task IT_VLC_016_RoleRestrictedEndpoints_OppositeRoleReturns403AuthForbiddenAndWritesNothing()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoAuth403");
        var v1 = await CreateLifecycleViaApiAsync(
            fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId, [fx.OrchardId]);
        var before = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        var representativeToken = await _client.GetAdminTokenAsync(_factory);

        var postJson = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId, designatedOrchardIds: [fx.OrchardId]);
        var putJson = BuildLifecyclePutJson(new DateOnly(2026, 6, 1), v1.RowVersion, "Role check",
            BuildReplacementTreeJson("Stage", "Seasonal", fx.InventoryItemId), [fx.OrchardId]);

        var endpoints = BuildLifecycleRequests(v1.Id, fx.VarietyId, fx.OrchardId, postJson, putJson);
        using var ownerClient = CreateAuthorizedClient(_factory, fx.Owner.Token);
        using var representativeClient = CreateAuthorizedClient(_factory, representativeToken);
        foreach (var endpoint in endpoints.Where(endpoint => endpoint.RequiredRole is not null))
        {
            var forbiddenClient = endpoint.RequiredRole == Roles.CooperativeRepresentative ? ownerClient : representativeClient;
            using var request = endpoint.BuildRequest();
            using var response = await forbiddenClient.SendAsync(request);
            await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        var after = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(before, after, "403 probes must not mutate the protocol");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var adoption = await db.ProtocolAdoptions.AsNoTracking()
            .SingleAsync(adoption => adoption.VarietyLifecycleId == v1.Id && adoption.MemberOrchardId == fx.OrchardId);
        Assert.That(adoption.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));
    }

    [Test]
    public async Task IT_VLC_017_ConcurrentCreate_GatedBarrier_Winner201Loser409AndSingleGraph()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoRaceCreate");
        var gate = new LifecycleConcurrencyGate(expectedCount: 2);

        using var raceFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(s => s.ServiceType == typeof(IVarietyLifecycleRepository));
                services.Replace(ServiceDescriptor.Scoped<IVarietyLifecycleRepository>(provider =>
                {
                    var inner = (IVarietyLifecycleRepository)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);
                    return new GatedVarietyLifecycleRepository(inner, createGate: gate, targetVarietyId: fx.VarietyId);
                }));
            });
        });

        var payloadJson = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        using var c1 = CreateAuthorizedClient(raceFactory, fx.CoopToken);
        using var c2 = CreateAuthorizedClient(raceFactory, fx.CoopToken);

        var t1 = SendRawJsonAsync(c1, HttpMethod.Post, "/api/variety-lifecycles", payloadJson);
        var t2 = SendRawJsonAsync(c2, HttpMethod.Post, "/api/variety-lifecycles", payloadJson);
        var responses = await Task.WhenAll(t1, t2);
        using var r1 = responses[0];
        using var r2 = responses[1];

        var winner = r1.StatusCode == HttpStatusCode.Created ? r1 : r2;
        var loser = r1.StatusCode == HttpStatusCode.Created ? r2 : r1;

        Assert.That(winner.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var winDto = await winner.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(_jsonOptions);
        Assert.That(winDto, Is.Not.Null);
        Assert.That(Convert.FromBase64String(winDto!.RowVersion).Length, Is.EqualTo(8));
        await AssertProblemDetailsAsync(loser, HttpStatusCode.Conflict, "VarietyLifecycle.ActiveLifecycleAlreadyExists");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roots = await db.VarietyLifecycles.AsNoTracking()
            .Where(l => l.VarietyId == fx.VarietyId)
            .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
            .ToListAsync();
        Assert.That(roots, Has.Count.EqualTo(1));
        Assert.That(roots[0].Id, Is.EqualTo(winDto.Id));
        Assert.That(roots[0].Version, Is.EqualTo(1));
        Assert.That(roots[0].IsCurrent, Is.True);
        Assert.That(roots[0].Stages, Has.Count.EqualTo(2));

        var audits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "VarietyLifecycle" && h.EntityId == winDto.Id)
            .ToListAsync();
        Assert.That(audits, Has.Count.EqualTo(1));
        Assert.That(audits[0].Action, Is.EqualTo("Create"));
    }

    [Test]
    public async Task IT_VLC_018_ConcurrentUpdate_GatedBarrier_Winner200Loser409AndExactSnapshots()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoRaceUpdate");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var gate = new LifecycleConcurrencyGate(expectedCount: 2);

        using var raceFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(s => s.ServiceType == typeof(IVarietyLifecycleRepository));
                services.Replace(ServiceDescriptor.Scoped<IVarietyLifecycleRepository>(provider =>
                {
                    var inner = (IVarietyLifecycleRepository)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);
                    return new GatedVarietyLifecycleRepository(inner, updateGate: gate, targetLifecycleId: v1.Id);
                }));
            });
        });

        var putJson1 = BuildLifecyclePutJson(new DateOnly(2026, 6, 1), v1.RowVersion, "Winner Jun",
            BuildReplacementTreeJson("Jun stage", "Jun seasonal", fx.InventoryItemId));
        var putJson2 = BuildLifecyclePutJson(new DateOnly(2026, 7, 1), v1.RowVersion, "Loser Jul",
            BuildReplacementTreeJson("Jul stage", "Jul seasonal", fx.InventoryItemId));

        using var c1 = CreateAuthorizedClient(raceFactory, fx.CoopToken);
        using var c2 = CreateAuthorizedClient(raceFactory, fx.CoopToken);

        var t1 = SendRawJsonAsync(c1, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", putJson1);
        var t2 = SendRawJsonAsync(c2, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", putJson2);
        var responses = await Task.WhenAll(t1, t2);
        using var r1 = responses[0];
        using var r2 = responses[1];

        var winnerResp = r1.StatusCode == HttpStatusCode.OK ? r1 : r2;
        var loserResp = r1.StatusCode == HttpStatusCode.OK ? r2 : r1;

        Assert.That(winnerResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var winDto = await winnerResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(_jsonOptions);
        Assert.That(winDto, Is.Not.Null);
        Assert.That(winDto!.Version, Is.EqualTo(2));
        Assert.That(winDto.IsCurrent, Is.True);
        Assert.That(Convert.FromBase64String(winDto.RowVersion).Length, Is.EqualTo(8));
        await AssertProblemDetailsAsync(loserResp, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roots = await db.VarietyLifecycles.AsNoTracking()
            .Where(l => l.VarietyId == fx.VarietyId)
            .OrderBy(l => l.Version)
            .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
            .ToListAsync();
        Assert.That(roots, Has.Count.EqualTo(2));
        Assert.That(roots[0].Id, Is.EqualTo(v1.Id));
        Assert.That(roots[0].IsCurrent, Is.False);
        Assert.That(roots[1].Id, Is.EqualTo(winDto.Id));
        Assert.That(roots[1].IsCurrent, Is.True);
        Assert.That(roots[1].EffectiveDate, Is.EqualTo(winDto.EffectiveDate));
        Assert.That(roots[1].Stages.Single().StageName, Is.EqualTo(winDto.Stages[0].StageName));

        var v2Audits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "VarietyLifecycle" && h.EntityId == winDto.Id)
            .ToListAsync();
        Assert.That(v2Audits, Has.Count.EqualTo(1));
        Assert.That(v2Audits[0].Action, Is.EqualTo("Update"));
    }

    [Test]
    public async Task IT_VLC_019_Update_AuditForeignKeyFault_Returns500AndRollsBackToUnchangedV1()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoFaultFk");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var beforeSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        var sink = new InMemoryLogSink();

        using var faultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidActorHistoryRepository>());
            });
        });

        using var client = CreateAuthorizedClient(faultFactory, fx.CoopToken);
        var putJson = BuildLifecyclePutJson(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "Rollback trigger",
            BuildReplacementTreeJson("Stage", "Seasonal", fx.InventoryItemId));
        using var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", putJson);

        await AssertProblemDetailsAsync(resp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(sink.Events.Any(e => e.Level >= LogEventLevel.Error && e.Exception is not null), Is.True);
        Assert.That(sink.Events.All(e => !e.RenderMessage(CultureInfo.InvariantCulture).Contains(fx.CoopRep.Password, StringComparison.Ordinal)), Is.True);

        var afterSnapshot = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(beforeSnapshot, afterSnapshot, "FK rollback must restore exact V1 RowVersion, children, and audits");
    }

    [Test]
    public async Task IT_VLC_020_NestedInvalidQuantitiesNullElementAndValidDecimalPersistence_VerifyFieldsAndNoWrites()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoDecimal");
        using var client = CreateAuthorizedClient(_factory, fx.CoopToken);
        var before = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);

        (string Label, string RawVal, string Field, string Code)[] badQuantities =
        [
            ("decimal-max", decimal.MaxValue.ToString(CultureInfo.InvariantCulture), "stages[0].seasonalStages[1].careActions[0].defaultQuantity", "VarietyLifecycle.DefaultQuantity.Invalid"),
            ("five-decimals", "1.12345", "stages[0].seasonalStages[1].careActions[0].defaultQuantity", "VarietyLifecycle.DefaultQuantity.ScalePrecision")
        ];

        foreach (var (label, rawVal, expectedField, expectedCode) in badQuantities)
        {
            var json = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId, defaultQuantityRaw: rawVal);
            using var resp = await SendRawJsonAsync(client, HttpMethod.Post, "/api/variety-lifecycles", json);
            using var doc = await AssertValidationProblemAsync(resp, label);
            AssertContainsValidationError(doc.RootElement, expectedField, expectedCode, label);
        }

        // stages[0].seasonalStages = [null]
        var nullSeasonalJson = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId, overrideFirstStageSeasonalJson: "[null]");
        using (var resp = await SendRawJsonAsync(client, HttpMethod.Post, "/api/variety-lifecycles", nullSeasonalJson))
        {
            using var doc = await AssertValidationProblemAsync(resp, "null-seasonal-element");
            AssertContainsValidationError(doc.RootElement, "stages[0].seasonalStages", "VarietyLifecycle.SeasonalStages.ElementRequired", "null-seasonal-element");
        }

        var afterNegative = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(before, afterNegative, "Invalid nested inputs must leave SQL unchanged");

        // Valid 3.7500 decimal persistence
        var validJson = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId, defaultQuantityRaw: "3.7500");
        using var okResp = await SendRawJsonAsync(client, HttpMethod.Post, "/api/variety-lifecycles", validJson);
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await okResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(_jsonOptions);
        Assert.That(created, Is.Not.Null);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var root = await db.VarietyLifecycles.AsNoTracking()
            .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
            .SingleAsync(l => l.Id == created!.Id);
        var watering = root.Stages.SelectMany(s => s.SeasonalStages).SelectMany(ss => ss.CareActions).Single(ca => ca.CareType == "Watering");
        Assert.That(watering.DefaultQuantity, Is.EqualTo(3.7500m));
    }

    [Test]
    public async Task IT_VLC_021_EditorReadValidators_EmptyGuidsOutOfRangeAndDefaultPagination_VerifyCodes()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoReadValidators");
        var before = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        using var client = CreateAuthorizedClient(_factory, fx.Token);

        using (var resp = await client.GetAsync($"/api/variety-lifecycles/{Guid.Empty}"))
        {
            await AssertValidationErrorAsync(resp, "id", "VarietyLifecycle.Id.Required", "detail-empty-guid");
        }

        using (var resp = await client.GetAsync($"/api/variety-lifecycles/{Guid.Empty}/versions"))
        {
            await AssertValidationErrorAsync(resp, "id", "VarietyLifecycle.Id.Required", "versions-empty-guid");
        }

        using (var resp = await client.GetAsync($"/api/variety-lifecycles/current?varietyId={Guid.Empty}"))
        {
            await AssertValidationErrorAsync(resp, "varietyId", "VarietyLifecycle.VarietyId.Required", "current-empty-guid");
        }

        using (var resp = await client.GetAsync("/api/variety-lifecycles?pageNumber=0&pageSize=20"))
        {
            await AssertValidationErrorAsync(resp, "pageNumber", "Common.PageNumber.OutOfRange", "pageNumber-0");
        }

        using (var resp = await client.GetAsync("/api/variety-lifecycles?pageNumber=1&pageSize=0"))
        {
            await AssertValidationErrorAsync(resp, "pageSize", "Common.PageSize.OutOfRange", "pageSize-0");
        }

        using (var resp = await client.GetAsync("/api/variety-lifecycles?pageNumber=1&pageSize=101"))
        {
            await AssertValidationErrorAsync(resp, "pageSize", "Common.PageSize.OutOfRange", "pageSize-101");
        }

        using var defaultResp = await client.GetAsync("/api/variety-lifecycles");
        Assert.That(defaultResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await defaultResp.Content.ReadFromJsonAsync<PaginatedList<VarietyLifecycleSummaryResponse>>(_jsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.That(paged!.Metadata.PageNumber, Is.EqualTo(1));
        Assert.That(paged.Metadata.PageSize, Is.EqualTo(20));

        var after = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(before, after, "Read endpoint calls must not write to SQL");
    }

    #endregion

    [Test]
    public async Task IT_VLC_022_OpenApiContractAndFourReadEndpoints_MatchContractAndWriteNothing()
    {
        var openApiJson = await _client.GetStringAsync("/openapi/v1.json");
        using var doc = JsonDocument.Parse(openApiJson);
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");

        AssertOpenApiOperation(paths, "/api/variety-lifecycles", "post", expectRequestBody: true, successStatus: "201", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles", "get", expectRequestBody: false, successStatus: "200", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles/{id}", "put", expectRequestBody: true, successStatus: "200", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles/{id}", "get", expectRequestBody: false, successStatus: "200", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles/current", "get", expectRequestBody: false, successStatus: "200", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles/{id}/versions", "get", expectRequestBody: false, successStatus: "200", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles/{id}/acknowledge-adoption", "post", expectRequestBody: false, successStatus: "200", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles/exceptions", "get", expectRequestBody: false, successStatus: "200", expectSuccessBody: true);
        AssertOpenApiOperation(paths, "/api/variety-lifecycles/exceptions/{adjustmentId}/review", "post", expectRequestBody: true, successStatus: "200", expectSuccessBody: true);

        Assert.That(paths.GetProperty("/api/variety-lifecycles").TryGetProperty("delete", out _), Is.False);
        Assert.That(paths.GetProperty("/api/variety-lifecycles/{id}").TryGetProperty("delete", out _), Is.False);

        var schemas = root.GetProperty("components").GetProperty("schemas");
        Assert.That(schemas.TryGetProperty("UpdateVarietyLifecycleRequest", out var updateReqSchema), Is.True);
        var updateProps = updateReqSchema.GetProperty("properties");
        Assert.That(updateProps.TryGetProperty("effectiveDate", out _), Is.True);
        Assert.That(updateProps.TryGetProperty("rowVersion", out _), Is.True);
        Assert.That(updateProps.TryGetProperty("stages", out _), Is.True);
        Assert.That(updateProps.TryGetProperty("reason", out _), Is.True);
        if (updateReqSchema.TryGetProperty("required", out var reqProp) && reqProp.ValueKind == JsonValueKind.Array)
        {
            var reqNames = reqProp.EnumerateArray().Select(e => e.GetString()).ToList();
            Assert.That(reqNames, Does.Not.Contain("reason"));
        }

        var controllerAuthAttr = typeof(VarietyLifecyclesController).GetCustomAttribute<AuthorizeAttribute>();
        foreach (var methodName in _controllerActionMethods)
        {
            var method = typeof(VarietyLifecyclesController).GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
            Assert.That(method, Is.Not.Null, methodName);
            Assert.That(method!.GetCustomAttribute<AllowAnonymousAttribute>(), Is.Null, methodName);
            var authAttr = method.GetCustomAttribute<AuthorizeAttribute>() ?? controllerAuthAttr;
            Assert.That(authAttr, Is.Not.Null, methodName);
            var expectedRoles = methodName switch
            {
                nameof(VarietyLifecyclesController.CreateAsync) or nameof(VarietyLifecyclesController.UpdateAsync)
                    or nameof(VarietyLifecyclesController.GetExceptionsAsync) or nameof(VarietyLifecyclesController.ReviewExceptionAsync)
                    => Roles.CooperativeRepresentative,
                nameof(VarietyLifecyclesController.AcknowledgeAdoptionAsync) => Roles.OrchardOwner,
                _ => Roles.CooperativeRepresentative + "," + Roles.OrchardOwner
            };
            Assert.That(authAttr!.Roles, Is.EqualTo(expectedRoles), methodName);
        }

        // Persist V1 -> V2 and confirm all 4 GET operations match contract & leave DB untouched
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoOpenApiReadOnly");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var v2 = await UpdateLifecycleViaApiAsync(fx.CoopToken, v1.Id, v1.RowVersion, new DateOnly(2026, 6, 1), "V2",
            BuildReplacementTreeJson("Stage", "Seasonal", fx.InventoryItemId));
        var before = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);

        var representativeToken = await _client.GetAdminTokenAsync(_factory);
        string[] lookupRoutes =
        [
            $"/api/variety-lifecycles/{v2.Id}",
            $"/api/variety-lifecycles/current?varietyId={fx.VarietyId}",
            $"/api/variety-lifecycles?varietyId={fx.VarietyId}&pageNumber=1&pageSize=20",
            $"/api/variety-lifecycles/{v2.Id}/versions"
        ];
        foreach (var (role, token) in new[] { (Roles.OrchardOwner, fx.Owner.Token), (Roles.CooperativeRepresentative, representativeToken) })
        {
            using var client = CreateAuthorizedClient(_factory, token);
            foreach (var route in lookupRoutes)
            {
                using var response = await client.GetAsync(route);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"{role} GET {route}");
            }
        }

        var after = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);
        AssertSnapshotsEqual(before, after, "Four GET endpoints must leave SQL state unchanged");
    }

    #region VLC Variant Ledger Parity Gaps (IT-VLC-023 to IT-VLC-035)

    [Test]
    public async Task IT_VLC_023_RootRequiredFields_All13RawJsonVariantsOnPostAndPut_Return400AndWriteNothing()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoB01");
        var v1 = await CreateLifecycleViaApiAsync(fx.CoopToken, fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId);

        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB01Post");
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var stagesJson = BuildMangoStagesArrayJson(fx.InventoryItemId);

        const string postMeta = "\"protocolCode\":\"VG-B01\",\"protocolName\":\"Coop Protocol\",\"approverTechnicalTitle\":\"Agronomist\",\"approverCredentialRef\":\"CERT-01\",";
        (string Id, string RawJson, string Field, string Code)[] postVariants =
        [
            ("B-01.1-P", $"{{{postMeta}\"effectiveDate\":\"2026-01-01\",\"stages\":{stagesJson}}}", "varietyId", "VarietyLifecycle.VarietyId.Required"),
            ("B-01.2-P", $"{{{postMeta}\"varietyId\":null,\"effectiveDate\":\"2026-01-01\",\"stages\":{stagesJson}}}", "varietyId", "VarietyLifecycle.VarietyId.Required"),
            ("B-01.3-P", $"{{{postMeta}\"varietyId\":\"{Guid.Empty}\",\"effectiveDate\":\"2026-01-01\",\"stages\":{stagesJson}}}", "varietyId", "VarietyLifecycle.VarietyId.Required"),
            ("B-01.4-P", $"{{{postMeta}\"varietyId\":\"{fxPost.VarietyId}\",\"stages\":{stagesJson}}}", "effectiveDate", "VarietyLifecycle.EffectiveDate.Required"),
            ("B-01.5-P", $"{{{postMeta}\"varietyId\":\"{fxPost.VarietyId}\",\"effectiveDate\":null,\"stages\":{stagesJson}}}", "effectiveDate", "VarietyLifecycle.EffectiveDate.Required"),
            ("B-01.6-P", $"{{{postMeta}\"varietyId\":\"{fxPost.VarietyId}\",\"effectiveDate\":\"2026-01-01\"}}", "stages", "VarietyLifecycle.Stages.Required"),
            ("B-01.7-P", $"{{{postMeta}\"varietyId\":\"{fxPost.VarietyId}\",\"effectiveDate\":\"2026-01-01\",\"stages\":null}}", "stages", "VarietyLifecycle.Stages.Required"),
            ("B-01.8-P", $"{{{postMeta}\"varietyId\":\"{fxPost.VarietyId}\",\"effectiveDate\":\"2026-01-01\",\"stages\":[]}}", "stages", "VarietyLifecycle.Stages.Required")
        ];

        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        foreach (var (id, json, field, code) in postVariants)
        {
            using var resp = await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", json);
            using var doc = await AssertValidationProblemAsync(resp, id);
            AssertContainsValidationError(doc.RootElement, field, code, id);
            if (field == "effectiveDate")
            {
                AssertDoesNotContainValidationCode(doc.RootElement, "Common.InvalidInputType", id);
            }
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-023 POST must write nothing");

        var rvJson = JsonSerializer.Serialize(v1.RowVersion);
        const string putMeta = "\"protocolName\":\"Coop Protocol\",\"approverTechnicalTitle\":\"Agronomist\",\"approverCredentialRef\":\"CERT-01\",\"changeSummary\":\"B01 check\",";
        (string Id, string RawJson, string Field, string Code)[] putVariants =
        [
            ("B-01.4-U", $"{{{putMeta}\"rowVersion\":{rvJson},\"reason\":\"r\",\"stages\":{stagesJson}}}", "effectiveDate", "VarietyLifecycle.EffectiveDate.Required"),
            ("B-01.5-U", $"{{{putMeta}\"effectiveDate\":null,\"rowVersion\":{rvJson},\"reason\":\"r\",\"stages\":{stagesJson}}}", "effectiveDate", "VarietyLifecycle.EffectiveDate.Required"),
            ("B-01.6-U", $"{{{putMeta}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":{rvJson},\"reason\":\"r\"}}", "stages", "VarietyLifecycle.Stages.Required"),
            ("B-01.7-U", $"{{{putMeta}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":{rvJson},\"reason\":\"r\",\"stages\":null}}", "stages", "VarietyLifecycle.Stages.Required"),
            ("B-01.8-U", $"{{{putMeta}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":{rvJson},\"reason\":\"r\",\"stages\":[]}}", "stages", "VarietyLifecycle.Stages.Required")
        ];

        using var putClient = CreateAuthorizedClient(_factory, fx.Token);
        foreach (var (id, json, field, code) in putVariants)
        {
            using var resp = await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", json);
            using var doc = await AssertValidationProblemAsync(resp, id);
            AssertContainsValidationError(doc.RootElement, field, code, id);
            if (field == "effectiveDate")
            {
                AssertDoesNotContainValidationCode(doc.RootElement, "Common.InvalidInputType", id);
            }
        }

        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fx.OrchardId, fx.VarietyId), "IT-VLC-023 PUT must write nothing");
    }

    [Test]
    public async Task IT_VLC_024_NestedNullCollectionsAndElements_All13RawJsonVariantsOnPostAndPut_Return400AndWriteNothing()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB02Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB02Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        (string Id, bool IsPost, string Field, string Code, string StagesJson)[] variants =
        [
            ("B-02.1-P", true, "stages", "VarietyLifecycle.Stages.ElementRequired", "[null]"),
            ("B-02.1-U", false, "stages", "VarietyLifecycle.Stages.ElementRequired", "[null]"),
            ("B-02.2-P", true, "stages[0].seasonalStages", "VarietyLifecycle.SeasonalStages.NotNull", BuildMangoStagesArrayJson(fxPost.InventoryItemId, omitStage0Seasonal: true)),
            ("B-02.2-U", false, "stages[0].seasonalStages", "VarietyLifecycle.SeasonalStages.NotNull", BuildMangoStagesArrayJson(fxPut.InventoryItemId, omitStage0Seasonal: true)),
            ("B-02.3-P", true, "stages[0].seasonalStages", "VarietyLifecycle.SeasonalStages.NotNull", BuildMangoStagesArrayJson(fxPost.InventoryItemId, stage0SeasonalRaw: "null")),
            ("B-02.3-U", false, "stages[0].seasonalStages", "VarietyLifecycle.SeasonalStages.NotNull", BuildMangoStagesArrayJson(fxPut.InventoryItemId, stage0SeasonalRaw: "null")),
            ("B-02.4-U", false, "stages[0].seasonalStages", "VarietyLifecycle.SeasonalStages.ElementRequired", BuildMangoStagesArrayJson(fxPut.InventoryItemId, stage0SeasonalRaw: "[null]")),
            ("B-02.5-P", true, "stages[0].seasonalStages[1].careActions", "VarietyLifecycle.CareActions.NotNull", BuildMangoStagesArrayJson(fxPost.InventoryItemId, omitVegCareActions: true)),
            ("B-02.5-U", false, "stages[0].seasonalStages[1].careActions", "VarietyLifecycle.CareActions.NotNull", BuildMangoStagesArrayJson(fxPut.InventoryItemId, omitVegCareActions: true)),
            ("B-02.6-P", true, "stages[0].seasonalStages[1].careActions", "VarietyLifecycle.CareActions.NotNull", BuildMangoStagesArrayJson(fxPost.InventoryItemId, vegCareActionsRaw: "null")),
            ("B-02.6-U", false, "stages[0].seasonalStages[1].careActions", "VarietyLifecycle.CareActions.NotNull", BuildMangoStagesArrayJson(fxPut.InventoryItemId, vegCareActionsRaw: "null")),
            ("B-02.7-P", true, "stages[0].seasonalStages[1].careActions", "VarietyLifecycle.CareActions.ElementRequired", BuildMangoStagesArrayJson(fxPost.InventoryItemId, vegCareActionsRaw: "[null]")),
            ("B-02.7-U", false, "stages[0].seasonalStages[1].careActions", "VarietyLifecycle.CareActions.ElementRequired", BuildMangoStagesArrayJson(fxPut.InventoryItemId, vegCareActionsRaw: "[null]"))
        ];

        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);
        foreach (var (id, isPost, field, code, stagesJson) in variants)
        {
            using var resp = isPost
                ? await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), stagesJson))
                : await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", stagesJson));
            using var doc = await AssertValidationProblemAsync(resp, id);
            AssertContainsValidationError(doc.RootElement, field, code, id);
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-024 POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-024 PUT must write nothing");
    }

    [Test]
    public async Task IT_VLC_025_StageOrderAndParentScope_All22VariantsOnPostAndPut_EnforcePositiveUniqueness()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB03Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB03Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        (string Prefix, string Field, string Code, Func<Guid, string> BuildStages)[] negDefs =
        [
            ("B-03.1", "stages[0].stageOrder", "VarietyLifecycle.StageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, stage0OrderRaw: "__OMIT__")),
            ("B-03.2", "stages[0].stageOrder", "VarietyLifecycle.StageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, stage0OrderRaw: "null")),
            ("B-03.3", "stages[0].stageOrder", "VarietyLifecycle.StageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, stage0OrderRaw: "0")),
            ("B-03.4", "stages[0].stageOrder", "VarietyLifecycle.StageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, stage0OrderRaw: "-1")),
            ("B-03.5", "stages[0].seasonalStages[1].stageOrder", "VarietyLifecycle.SeasonalStageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, vegOrderRaw: "__OMIT__")),
            ("B-03.6", "stages[0].seasonalStages[1].stageOrder", "VarietyLifecycle.SeasonalStageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, vegOrderRaw: "null")),
            ("B-03.7", "stages[0].seasonalStages[1].stageOrder", "VarietyLifecycle.SeasonalStageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, vegOrderRaw: "0")),
            ("B-03.8", "stages[0].seasonalStages[1].stageOrder", "VarietyLifecycle.SeasonalStageOrder.Invalid", itemId => BuildMangoStagesArrayJson(itemId, vegOrderRaw: "-1")),
            ("B-03.9", "stages", "VarietyLifecycle.StageOrder.Duplicate", itemId => BuildMangoStagesArrayJson(itemId, stage0OrderRaw: "10", stage1OrderRaw: "10")),
            ("B-03.10", "stages[0].seasonalStages", "VarietyLifecycle.SeasonalStageOrder.Duplicate", itemId => BuildMangoStagesArrayJson(itemId, harvestOrderRaw: "10", vegOrderRaw: "10"))
        ];

        foreach (var (prefix, field, code, buildStages) in negDefs)
        {
            using (var respP = await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), buildStages(fxPost.InventoryItemId))))
            using (var docP = await AssertValidationProblemAsync(respP, prefix + "-P"))
            {
                AssertContainsValidationError(docP.RootElement, field, code, prefix + "-P");
            }

            using (var respU = await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", buildStages(fxPut.InventoryItemId))))
            using (var docU = await AssertValidationProblemAsync(respU, prefix + "-U"))
            {
                AssertContainsValidationError(docU.RootElement, field, code, prefix + "-U");
            }
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-025 negative POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-025 negative PUT must write nothing");

        // Positive cross-parent controls B-03.11-P and B-03.11-U
        var fxCross = await SeedVarietyLifecycleFixtureAsync("MangoB03Cross");
        var crossStages = BuildCrossParentSameOrderStagesJson(fxCross.InventoryItemId);
        using var crossClient = CreateAuthorizedClient(_factory, fxCross.Token);

        using var postOk = await SendRawJsonAsync(crossClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxCross.VarietyId, new DateOnly(2026, 1, 1), crossStages));
        Assert.That(postOk.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await postOk.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(_jsonOptions);
        Assert.That(created, Is.Not.Null);
        Assert.That(Convert.FromBase64String(created!.RowVersion).Length, Is.EqualTo(8));
        await AssertCrossParentOrdersInSqlAsync(created.Id);

        using var putOk = await SendRawJsonAsync(crossClient, HttpMethod.Put, $"/api/variety-lifecycles/{created.Id}", WrapPutStages(new DateOnly(2026, 6, 1), created.RowVersion, "Cross parent", crossStages));
        Assert.That(putOk.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var updated = await putOk.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(_jsonOptions);
        Assert.That(updated, Is.Not.Null);
        Assert.That(Convert.FromBase64String(updated!.RowVersion).Length, Is.EqualTo(8));
        await AssertCrossParentOrdersInSqlAsync(updated.Id);
    }

    [Test]
    public async Task IT_VLC_026_StageNamesTwoLevel_All24VariantsOnPostAndPut_EnforceRequiredAndMax100()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB04Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB04Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        var name100 = new string('A', 100);
        var name101 = new string('A', 101);
        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        (string Prefix, string Field, string Code, Func<Guid, string> BuildStages)[] negDefs =
        [
            ("B-04.1", "stages[0].stageName", "VarietyLifecycle.StageName.Required", itemId => BuildMangoStagesArrayJson(itemId, stage0NameRaw: "__OMIT__")),
            ("B-04.2", "stages[0].stageName", "VarietyLifecycle.StageName.Required", itemId => BuildMangoStagesArrayJson(itemId, stage0NameRaw: "null")),
            ("B-04.3", "stages[0].stageName", "VarietyLifecycle.StageName.Required", itemId => BuildMangoStagesArrayJson(itemId, stage0NameRaw: "\"\"")),
            ("B-04.4", "stages[0].stageName", "VarietyLifecycle.StageName.Required", itemId => BuildMangoStagesArrayJson(itemId, stage0NameRaw: "\"   \"")),
            ("B-04.6", "stages[0].stageName", "VarietyLifecycle.StageName.TooLong", itemId => BuildMangoStagesArrayJson(itemId, stage0NameRaw: JsonSerializer.Serialize(name101))),
            ("B-04.7", "stages[0].seasonalStages[1].stageName", "VarietyLifecycle.SeasonalStageName.Required", itemId => BuildMangoStagesArrayJson(itemId, vegNameRaw: "__OMIT__")),
            ("B-04.8", "stages[0].seasonalStages[1].stageName", "VarietyLifecycle.SeasonalStageName.Required", itemId => BuildMangoStagesArrayJson(itemId, vegNameRaw: "null")),
            ("B-04.9", "stages[0].seasonalStages[1].stageName", "VarietyLifecycle.SeasonalStageName.Required", itemId => BuildMangoStagesArrayJson(itemId, vegNameRaw: "\"\"")),
            ("B-04.10", "stages[0].seasonalStages[1].stageName", "VarietyLifecycle.SeasonalStageName.Required", itemId => BuildMangoStagesArrayJson(itemId, vegNameRaw: "\"   \"")),
            ("B-04.12", "stages[0].seasonalStages[1].stageName", "VarietyLifecycle.SeasonalStageName.TooLong", itemId => BuildMangoStagesArrayJson(itemId, vegNameRaw: JsonSerializer.Serialize(name101)))
        ];

        foreach (var (prefix, field, code, buildStages) in negDefs)
        {
            using (var respP = await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), buildStages(fxPost.InventoryItemId))))
            using (var docP = await AssertValidationProblemAsync(respP, prefix + "-P"))
            {
                AssertContainsValidationError(docP.RootElement, field, code, prefix + "-P");
            }

            using (var respU = await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", buildStages(fxPut.InventoryItemId))))
            using (var docU = await AssertValidationProblemAsync(respU, prefix + "-U"))
            {
                AssertContainsValidationError(docU.RootElement, field, code, prefix + "-U");
            }
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-026 negative POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-026 negative PUT must write nothing");

        // Positive 100-char controls: B-04.5-P/U (lifecycle stageName) & B-04.11-P/U (seasonal stageName)
        var fxPos1 = await SeedVarietyLifecycleFixtureAsync("MangoB04Pos1");
        using var posClient1 = CreateAuthorizedClient(_factory, fxPos1.Token);
        var c1 = await PostRawLifecycleExpect201Async(posClient1, WrapPostStages(fxPos1.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPos1.InventoryItemId, stage0NameRaw: JsonSerializer.Serialize(name100))));
        var u1 = await PutRawLifecycleExpect200Async(posClient1, c1.Id, WrapPutStages(new DateOnly(2026, 6, 1), c1.RowVersion, "100 lifecycle", BuildMangoStagesArrayJson(fxPos1.InventoryItemId, stage0NameRaw: JsonSerializer.Serialize(name100))));

        var fxPos2 = await SeedVarietyLifecycleFixtureAsync("MangoB04Pos2");
        using var posClient2 = CreateAuthorizedClient(_factory, fxPos2.Token);
        var c2 = await PostRawLifecycleExpect201Async(posClient2, WrapPostStages(fxPos2.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPos2.InventoryItemId, vegNameRaw: JsonSerializer.Serialize(name100))));
        var u2 = await PutRawLifecycleExpect200Async(posClient2, c2.Id, WrapPutStages(new DateOnly(2026, 6, 1), c2.RowVersion, "100 seasonal", BuildMangoStagesArrayJson(fxPos2.InventoryItemId, vegNameRaw: JsonSerializer.Serialize(name100))));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] lifecycleStageCheckIds = [c1.Id, u1.Id];
        foreach (var id in lifecycleStageCheckIds)
        {
            var root = await db.VarietyLifecycles.AsNoTracking().Include(l => l.Stages).SingleAsync(l => l.Id == id);
            Assert.That(root.Stages.Single(s => s.StageOrder == 30).StageName, Is.EqualTo(name100));
        }

        Guid[] seasonalStageCheckIds = [c2.Id, u2.Id];
        foreach (var id in seasonalStageCheckIds)
        {
            var root = await db.VarietyLifecycles.AsNoTracking().Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).SingleAsync(l => l.Id == id);
            var veg = root.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 10);
            Assert.That(veg.StageName, Is.EqualTo(name100));
        }
    }

    [Test]
    public async Task IT_VLC_027_HierarchyCompleteness_All4VariantsOnPostAndPut_RejectGlobalEmptyAllowLeafEmpty()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB05Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB05Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        // B-05.1-P / B-05.1-U: every stage has seasonalStages: []
        using (var respP = await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPost.InventoryItemId, stage0SeasonalRaw: "[]"))))
        using (var docP = await AssertValidationProblemAsync(respP, "B-05.1-P"))
        {
            AssertContainsValidationError(docP.RootElement, "stages", "VarietyLifecycle.SeasonalStages.Required", "B-05.1-P");
        }

        using (var respU = await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", BuildMangoStagesArrayJson(fxPut.InventoryItemId, stage0SeasonalRaw: "[]"))))
        using (var docU = await AssertValidationProblemAsync(respU, "B-05.1-U"))
        {
            AssertContainsValidationError(docU.RootElement, "stages", "VarietyLifecycle.SeasonalStages.Required", "B-05.1-U");
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "B-05.1-P must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "B-05.1-U must write nothing");

        // B-05.2-P / B-05.2-U: stages[1].seasonalStages = [] and stages[0].seasonalStages[0].careActions = []
        var cOk = await PostRawLifecycleExpect201Async(postClient, WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPost.InventoryItemId)));
        var uOk = await PutRawLifecycleExpect200Async(putClient, v1.Id, WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "Valid leaf empty", BuildMangoStagesArrayJson(fxPut.InventoryItemId)));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] leafCheckIds = [cOk.Id, uOk.Id];
        foreach (var id in leafCheckIds)
        {
            var root = await db.VarietyLifecycles.AsNoTracking()
                .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == id);
            Assert.That(root.Stages.Single(s => s.StageOrder == 10).SeasonalStages, Is.Empty);
            Assert.That(root.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 20).CareActions, Is.Empty);
        }
    }

    [Test]
    public async Task IT_VLC_028_CareTypeAndRecurrenceExactTokens_All22VariantsOnPostAndPut_Avoid500Errors()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB06Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB06Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        var care100 = new string('C', 100);
        var care101 = new string('C', 101);
        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        (string Prefix, string Field, string Code, Func<Guid, string> BuildStages)[] negDefs =
        [
            ("B-06.1", "stages[0].seasonalStages[1].careActions[0].careType", "VarietyLifecycle.CareType.Required", itemId => BuildMangoStagesArrayJson(itemId, wateringCareTypeRaw: "__OMIT__")),
            ("B-06.2", "stages[0].seasonalStages[1].careActions[0].careType", "VarietyLifecycle.CareType.Required", itemId => BuildMangoStagesArrayJson(itemId, wateringCareTypeRaw: "null")),
            ("B-06.3", "stages[0].seasonalStages[1].careActions[0].careType", "VarietyLifecycle.CareType.Required", itemId => BuildMangoStagesArrayJson(itemId, wateringCareTypeRaw: "\"\"")),
            ("B-06.4", "stages[0].seasonalStages[1].careActions[0].careType", "VarietyLifecycle.CareType.Required", itemId => BuildMangoStagesArrayJson(itemId, wateringCareTypeRaw: "\"   \"")),
            ("B-06.6", "stages[0].seasonalStages[1].careActions[0].careType", "VarietyLifecycle.CareType.TooLong", itemId => BuildMangoStagesArrayJson(itemId, wateringCareTypeRaw: JsonSerializer.Serialize(care101))),
            ("B-06.7", "stages[0].seasonalStages[1].careActions[0].recurrence", "VarietyLifecycle.Recurrence.Invalid", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "__OMIT__")),
            ("B-06.8", "stages[0].seasonalStages[1].careActions[0].recurrence", "VarietyLifecycle.Recurrence.Invalid", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "null")),
            ("B-06.9", "stages[0].seasonalStages[1].careActions[0].recurrence", "VarietyLifecycle.Recurrence.Invalid", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"\"")),
            ("B-06.10", "stages[0].seasonalStages[1].careActions[0].recurrence", "VarietyLifecycle.Recurrence.Invalid", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"   \"")),
            ("B-06.11", "stages[0].seasonalStages[1].careActions[0].recurrence", "VarietyLifecycle.Recurrence.Invalid", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"InvalidType\""))
        ];

        foreach (var (prefix, field, code, buildStages) in negDefs)
        {
            using (var respP = await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), buildStages(fxPost.InventoryItemId))))
            using (var docP = await AssertValidationProblemAsync(respP, prefix + "-P"))
            {
                AssertContainsValidationError(docP.RootElement, field, code, prefix + "-P");
            }

            using (var respU = await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", buildStages(fxPut.InventoryItemId))))
            using (var docU = await AssertValidationProblemAsync(respU, prefix + "-U"))
            {
                AssertContainsValidationError(docU.RootElement, field, code, prefix + "-U");
            }
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-028 negative POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-028 negative PUT must write nothing");

        // Positive 100-char careType controls: B-06.5-P & B-06.5-U
        var fxPos = await SeedVarietyLifecycleFixtureAsync("MangoB06Pos");
        using var posClient = CreateAuthorizedClient(_factory, fxPos.Token);
        var cOk = await PostRawLifecycleExpect201Async(posClient, WrapPostStages(fxPos.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPos.InventoryItemId, wateringCareTypeRaw: JsonSerializer.Serialize(care100))));
        var uOk = await PutRawLifecycleExpect200Async(posClient, cOk.Id, WrapPutStages(new DateOnly(2026, 6, 1), cOk.RowVersion, "care100", BuildMangoStagesArrayJson(fxPos.InventoryItemId, wateringCareTypeRaw: JsonSerializer.Serialize(care100))));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] careCheckIds = [cOk.Id, uOk.Id];
        foreach (var id in careCheckIds)
        {
            var root = await db.VarietyLifecycles.AsNoTracking()
                .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == id);
            var actions = root.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions;
            Assert.That(actions.Any(a => a.CareType == care100), Is.True);
        }
    }

    [Test]
    public async Task IT_VLC_029_RecurringRules_All14VariantsOnPostAndPut_EnforceCycleIntervalAndNullMilestone()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB07Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB07Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        (string Prefix, Func<Guid, string> BuildStages)[] negDefs =
        [
            ("B-07.1", itemId => BuildMangoStagesArrayJson(itemId, wateringCycleRaw: "__OMIT__", wateringMilestoneRaw: "null")),
            ("B-07.2", itemId => BuildMangoStagesArrayJson(itemId, wateringCycleRaw: "null", wateringMilestoneRaw: "null")),
            ("B-07.3", itemId => BuildMangoStagesArrayJson(itemId, wateringCycleRaw: "0", wateringMilestoneRaw: "null")),
            ("B-07.4", itemId => BuildMangoStagesArrayJson(itemId, wateringCycleRaw: "-1", wateringMilestoneRaw: "null")),
            ("B-07.5", itemId => BuildMangoStagesArrayJson(itemId, wateringCycleRaw: "7", wateringMilestoneRaw: "\"Planting\""))
        ];

        foreach (var (prefix, buildStages) in negDefs)
        {
            using (var respP = await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), buildStages(fxPost.InventoryItemId))))
            using (var docP = await AssertValidationProblemAsync(respP, prefix + "-P"))
            {
                AssertContainsValidationError(docP.RootElement, "stages[0].seasonalStages[1].careActions[0]", "VarietyLifecycle.RecurringRule.Invalid", prefix + "-P");
            }

            using (var respU = await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", buildStages(fxPut.InventoryItemId))))
            using (var docU = await AssertValidationProblemAsync(respU, prefix + "-U"))
            {
                AssertContainsValidationError(docU.RootElement, "stages[0].seasonalStages[1].careActions[0]", "VarietyLifecycle.RecurringRule.Invalid", prefix + "-U");
            }
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-029 negative POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-029 negative PUT must write nothing");

        // Positive controls: B-07.6-P/U (cycle=1, milestone=null) and B-07.7-P/U (cycle=7, omit milestone)
        var fx1 = await SeedVarietyLifecycleFixtureAsync("MangoB07Pos1");
        using var pc1 = CreateAuthorizedClient(_factory, fx1.Token);
        var c1 = await PostRawLifecycleExpect201Async(pc1, WrapPostStages(fx1.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fx1.InventoryItemId, wateringCycleRaw: "1", wateringMilestoneRaw: "null")));
        var u1 = await PutRawLifecycleExpect200Async(pc1, c1.Id, WrapPutStages(new DateOnly(2026, 6, 1), c1.RowVersion, "cycle1", BuildMangoStagesArrayJson(fx1.InventoryItemId, wateringCycleRaw: "1", wateringMilestoneRaw: "null")));

        var fx2 = await SeedVarietyLifecycleFixtureAsync("MangoB07Pos2");
        using var pc2 = CreateAuthorizedClient(_factory, fx2.Token);
        var c2 = await PostRawLifecycleExpect201Async(pc2, WrapPostStages(fx2.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fx2.InventoryItemId, wateringCycleRaw: "7", wateringMilestoneRaw: "__OMIT__")));
        var u2 = await PutRawLifecycleExpect200Async(pc2, c2.Id, WrapPutStages(new DateOnly(2026, 6, 1), c2.RowVersion, "omitMilestone", BuildMangoStagesArrayJson(fx2.InventoryItemId, wateringCycleRaw: "7", wateringMilestoneRaw: "__OMIT__")));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (Guid Id, int ExpectedCycle)[] recurringChecks = [(c1.Id, 1), (u1.Id, 1), (c2.Id, 7), (u2.Id, 7)];
        foreach (var (id, expectedCycle) in recurringChecks)
        {
            var root = await db.VarietyLifecycles.AsNoTracking()
                .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == id);
            var watering = root.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions.Single(ca => ca.CareType == "Watering");
            Assert.That(watering.Recurrence, Is.EqualTo(CareActionRecurrence.Recurring));
            Assert.That(watering.CycleIntervalDays, Is.EqualTo(expectedCycle));
            Assert.That(watering.Milestone, Is.Null);
        }
    }

    [Test]
    public async Task IT_VLC_030_OneTimeRules_All16VariantsOnPostAndPut_EnforceTrimmedMilestone150AndNullCycle()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB08Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB08Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        var m150 = new string('M', 150);
        var m151 = new string('M', 151);
        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        (string Prefix, Func<Guid, string> BuildStages)[] negDefs =
        [
            ("B-08.1", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "null", wateringMilestoneRaw: "__OMIT__")),
            ("B-08.2", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "null", wateringMilestoneRaw: "null")),
            ("B-08.3", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "null", wateringMilestoneRaw: "\"\"")),
            ("B-08.4", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "null", wateringMilestoneRaw: "\"   \"")),
            ("B-08.6", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "null", wateringMilestoneRaw: JsonSerializer.Serialize(m151))),
            ("B-08.7", itemId => BuildMangoStagesArrayJson(itemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "1", wateringMilestoneRaw: "\"Day 14\""))
        ];

        foreach (var (prefix, buildStages) in negDefs)
        {
            using (var respP = await SendRawJsonAsync(postClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), buildStages(fxPost.InventoryItemId))))
            using (var docP = await AssertValidationProblemAsync(respP, prefix + "-P"))
            {
                AssertContainsValidationError(docP.RootElement, "stages[0].seasonalStages[1].careActions[0]", "VarietyLifecycle.OneTimeRule.Invalid", prefix + "-P");
            }

            using (var respU = await SendRawJsonAsync(putClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", buildStages(fxPut.InventoryItemId))))
            using (var docU = await AssertValidationProblemAsync(respU, prefix + "-U"))
            {
                AssertContainsValidationError(docU.RootElement, "stages[0].seasonalStages[1].careActions[0]", "VarietyLifecycle.OneTimeRule.Invalid", prefix + "-U");
            }
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-030 negative POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-030 negative PUT must write nothing");

        // Positive controls: B-08.5-P/U (150 'M') & B-08.8-P/U ("Day 14", omit cycleIntervalDays)
        var fx1 = await SeedVarietyLifecycleFixtureAsync("MangoB08Pos1");
        using var pc1 = CreateAuthorizedClient(_factory, fx1.Token);
        var c1 = await PostRawLifecycleExpect201Async(pc1, WrapPostStages(fx1.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fx1.InventoryItemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "null", wateringMilestoneRaw: JsonSerializer.Serialize(m150))));
        var u1 = await PutRawLifecycleExpect200Async(pc1, c1.Id, WrapPutStages(new DateOnly(2026, 6, 1), c1.RowVersion, "m150", BuildMangoStagesArrayJson(fx1.InventoryItemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "null", wateringMilestoneRaw: JsonSerializer.Serialize(m150))));

        var fx2 = await SeedVarietyLifecycleFixtureAsync("MangoB08Pos2");
        using var pc2 = CreateAuthorizedClient(_factory, fx2.Token);
        var c2 = await PostRawLifecycleExpect201Async(pc2, WrapPostStages(fx2.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fx2.InventoryItemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "__OMIT__", wateringMilestoneRaw: "\"Day 14\"")));
        var u2 = await PutRawLifecycleExpect200Async(pc2, c2.Id, WrapPutStages(new DateOnly(2026, 6, 1), c2.RowVersion, "omitCycle", BuildMangoStagesArrayJson(fx2.InventoryItemId, wateringRecurrenceRaw: "\"OneTime\"", wateringCycleRaw: "__OMIT__", wateringMilestoneRaw: "\"Day 14\"")));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (Guid Id, string ExpectedMilestone)[] milestoneChecks = [(c1.Id, m150), (u1.Id, m150), (c2.Id, "Day 14"), (u2.Id, "Day 14")];
        foreach (var (id, expectedMilestone) in milestoneChecks)
        {
            var root = await db.VarietyLifecycles.AsNoTracking()
                .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == id);
            var watering = root.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions.Single(ca => ca.CareType == "Watering");
            Assert.That(watering.Recurrence, Is.EqualTo(CareActionRecurrence.OneTime));
            Assert.That(watering.Milestone, Is.EqualTo(expectedMilestone));
            Assert.That(watering.CycleIntervalDays, Is.Null);
        }
    }

    [Test]
    public async Task IT_VLC_031_OptionalInventoryReference_All6VariantsOnPostAndPut_RejectEmptyGuidAllowNullOrOmitted()
    {
        var fxNegPost = await SeedVarietyLifecycleFixtureAsync("MangoB09NegP");
        var fxNegPut = await SeedVarietyLifecycleFixtureAsync("MangoB09NegU");
        var v1Neg = await CreateLifecycleViaApiAsync(fxNegPut.CoopToken, fxNegPut.VarietyId, new DateOnly(2026, 1, 1), fxNegPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxNegPost.OrchardId, fxNegPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxNegPut.OrchardId, fxNegPut.VarietyId);

        using var negPostClient = CreateAuthorizedClient(_factory, fxNegPost.Token);
        using var negPutClient = CreateAuthorizedClient(_factory, fxNegPut.Token);

        var emptyGuidJson = $"\"{Guid.Empty}\"";
        using (var respP = await SendRawJsonAsync(negPostClient, HttpMethod.Post, "/api/variety-lifecycles", WrapPostStages(fxNegPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxNegPost.InventoryItemId, wateringInvIdRaw: emptyGuidJson))))
        using (var docP = await AssertValidationProblemAsync(respP, "B-09.1-P"))
        {
            AssertContainsValidationError(docP.RootElement, "stages[0].seasonalStages[1].careActions[0].defaultInputProductId", VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid, "B-09.1-P");
        }

        using (var respU = await SendRawJsonAsync(negPutClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1Neg.Id}", WrapPutStages(new DateOnly(2026, 6, 1), v1Neg.RowVersion, "r", BuildMangoStagesArrayJson(fxNegPut.InventoryItemId, wateringInvIdRaw: emptyGuidJson))))
        using (var docU = await AssertValidationProblemAsync(respU, "B-09.1-U"))
        {
            AssertContainsValidationError(docU.RootElement, "stages[0].seasonalStages[1].careActions[0].defaultInputProductId", VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid, "B-09.1-U");
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxNegPost.OrchardId, fxNegPost.VarietyId), "B-09.1-P must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxNegPut.OrchardId, fxNegPut.VarietyId), "B-09.1-U must write nothing");

        // Positive controls: B-09.2-P/U (omit both) and B-09.3-P/U (null both)
        var fx1 = await SeedVarietyLifecycleFixtureAsync("MangoB09Omit");
        using var c1Client = CreateAuthorizedClient(_factory, fx1.Token);
        var c1 = await PostRawLifecycleExpect201Async(c1Client, WrapPostStages(fx1.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fx1.InventoryItemId, wateringInvIdRaw: "__OMIT__", wateringQtyRaw: "__OMIT__")));
        var u1 = await PutRawLifecycleExpect200Async(c1Client, c1.Id, WrapPutStages(new DateOnly(2026, 6, 1), c1.RowVersion, "omitInv", BuildMangoStagesArrayJson(fx1.InventoryItemId, wateringInvIdRaw: "__OMIT__", wateringQtyRaw: "__OMIT__")));

        var fx2 = await SeedVarietyLifecycleFixtureAsync("MangoB09Null");
        using var c2Client = CreateAuthorizedClient(_factory, fx2.Token);
        var c2 = await PostRawLifecycleExpect201Async(c2Client, WrapPostStages(fx2.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fx2.InventoryItemId, wateringInvIdRaw: "null", wateringQtyRaw: "null")));
        var u2 = await PutRawLifecycleExpect200Async(c2Client, c2.Id, WrapPutStages(new DateOnly(2026, 6, 1), c2.RowVersion, "nullInv", BuildMangoStagesArrayJson(fx2.InventoryItemId, wateringInvIdRaw: "null", wateringQtyRaw: "null")));

        (HttpClient Client, Guid Id)[] inventoryChecks = [(c1Client, c1.Id), (c1Client, u1.Id), (c2Client, c2.Id), (c2Client, u2.Id)];
        foreach (var (client, id) in inventoryChecks)
        {
            var detail = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{id}", _jsonOptions);
            var w = detail!.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions.Single(ca => ca.CareType == "Watering");
            Assert.That(w.DefaultInputProductId, Is.Null);
            Assert.That(w.DefaultInputProductName, Is.Null);
            Assert.That(w.DefaultInputProductRegistrationCode, Is.Null);
            Assert.That(w.DefaultInputProductVietGapStatus, Is.Null);
            Assert.That(w.PreHarvestIntervalDays, Is.Null);
            Assert.That(w.DefaultQuantity, Is.Null);
        }
    }

    [Test]
    public async Task IT_VLC_032_ExactDecimalQuantityBoundaries_All14VariantsOnPostAndPut_Enforce18Scale4()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB10Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB10Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        const string field = "stages[0].seasonalStages[1].careActions[0].defaultQuantity";
        (string Id, bool IsPost, string RawQty, string ExpectedCode, bool CheckNoScaleCode)[] negVariants =
        [
            ("B-10.1-P", true, "0", "VarietyLifecycle.DefaultQuantity.Invalid", false),
            ("B-10.1-U", false, "0", "VarietyLifecycle.DefaultQuantity.Invalid", false),
            ("B-10.2-P", true, "-1.5", "VarietyLifecycle.DefaultQuantity.Invalid", false),
            ("B-10.2-U", false, "-1.5", "VarietyLifecycle.DefaultQuantity.Invalid", false),
            ("B-10.3-P", true, "100000000000000", "VarietyLifecycle.DefaultQuantity.Invalid", true),
            ("B-10.3-U", false, "100000000000000", "VarietyLifecycle.DefaultQuantity.Invalid", true),
            ("B-10.4-U", false, "79228162514264337593543950335", "VarietyLifecycle.DefaultQuantity.Invalid", true),
            ("B-10.5-P", true, "-79228162514264337593543950335", "VarietyLifecycle.DefaultQuantity.Invalid", true),
            ("B-10.5-U", false, "-79228162514264337593543950335", "VarietyLifecycle.DefaultQuantity.Invalid", true),
            ("B-10.6-U", false, "1.12345", "VarietyLifecycle.DefaultQuantity.ScalePrecision", false)
        ];

        foreach (var (id, isPost, rawQty, expectedCode, checkNoScale) in negVariants)
        {
            var json = isPost
                ? WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPost.InventoryItemId, wateringQtyRaw: rawQty))
                : WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", BuildMangoStagesArrayJson(fxPut.InventoryItemId, wateringQtyRaw: rawQty));
            using var resp = await SendRawJsonAsync(isPost ? postClient : putClient, isPost ? HttpMethod.Post : HttpMethod.Put, isPost ? "/api/variety-lifecycles" : $"/api/variety-lifecycles/{v1.Id}", json);
            using var doc = await AssertValidationProblemAsync(resp, id);
            AssertContainsValidationError(doc.RootElement, field, expectedCode, id);
            if (checkNoScale)
            {
                AssertDoesNotContainValidationCode(doc.RootElement, "VarietyLifecycle.DefaultQuantity.ScalePrecision", id);
            }
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-032 negative POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-032 negative PUT must write nothing");

        // Positive boundaries: B-10.7-P/U (0.0001) and B-10.8-P/U (99999999999999.9999)
        var fxMin = await SeedVarietyLifecycleFixtureAsync("MangoB10Min");
        using var cMinClient = CreateAuthorizedClient(_factory, fxMin.Token);
        var cMin = await PostRawLifecycleExpect201Async(cMinClient, WrapPostStages(fxMin.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxMin.InventoryItemId, wateringQtyRaw: "0.0001")));
        var uMin = await PutRawLifecycleExpect200Async(cMinClient, cMin.Id, WrapPutStages(new DateOnly(2026, 6, 1), cMin.RowVersion, "minQty", BuildMangoStagesArrayJson(fxMin.InventoryItemId, wateringQtyRaw: "0.0001")));

        var fxMax = await SeedVarietyLifecycleFixtureAsync("MangoB10Max");
        using var cMaxClient = CreateAuthorizedClient(_factory, fxMax.Token);
        var cMax = await PostRawLifecycleExpect201Async(cMaxClient, WrapPostStages(fxMax.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxMax.InventoryItemId, wateringQtyRaw: "99999999999999.9999")));
        var uMax = await PutRawLifecycleExpect200Async(cMaxClient, cMax.Id, WrapPutStages(new DateOnly(2026, 6, 1), cMax.RowVersion, "maxQty", BuildMangoStagesArrayJson(fxMax.InventoryItemId, wateringQtyRaw: "99999999999999.9999")));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (HttpClient Client, Guid Id, decimal ExpectedQty)[] qtyChecks =
        [
            (cMinClient, cMin.Id, 0.0001m),
            (cMinClient, uMin.Id, 0.0001m),
            (cMaxClient, cMax.Id, 99999999999999.9999m),
            (cMaxClient, uMax.Id, 99999999999999.9999m)
        ];
        foreach (var (client, id, expectedQty) in qtyChecks)
        {
            var detail = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{id}", _jsonOptions);
            var wDto = detail!.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions.Single(ca => ca.CareType == "Watering");
            Assert.That(wDto.DefaultQuantity, Is.EqualTo(expectedQty));

            var sqlRoot = await db.VarietyLifecycles.AsNoTracking()
                .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == id);
            var wSql = sqlRoot.Stages.Single(s => s.StageOrder == 30).SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions.Single(ca => ca.CareType == "Watering");
            Assert.That(wSql.DefaultQuantity, Is.EqualTo(expectedQty));
        }
    }

    [Test]
    public async Task IT_VLC_033_OptionalUnboundedTextRetention_All12VariantsOnPostAndPut_PersistNullOmittedAnd5001Chars()
    {
        var g5001 = new string('G', 5001);
        var i5001 = new string('I', 5001);

        (string Label, string GuidanceRaw, string? ExpectedGuidance, string InstructionsRaw, string? ExpectedInstructions)[] specs =
        [
            ("omit-guidance", "__OMIT__", null, "\"Water thoroughly\"", "Water thoroughly"),
            ("null-guidance", "null", null, "\"Water thoroughly\"", "Water thoroughly"),
            ("5001-guidance", JsonSerializer.Serialize(g5001), g5001, "\"Water thoroughly\"", "Water thoroughly"),
            ("omit-instructions", "\"Manage canopy\"", "Manage canopy", "__OMIT__", null),
            ("null-instructions", "\"Manage canopy\"", "Manage canopy", "null", null),
            ("5001-instructions", "\"Manage canopy\"", "Manage canopy", JsonSerializer.Serialize(i5001), i5001)
        ];

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        foreach (var (label, guidanceRaw, expectedGuidance, instructionsRaw, expectedInstructions) in specs)
        {
            var fx = await SeedVarietyLifecycleFixtureAsync($"MangoB11_{label}");
            using var client = CreateAuthorizedClient(_factory, fx.Token);
            var stagesJson = BuildMangoStagesArrayJson(fx.InventoryItemId, stage0GuidanceRaw: guidanceRaw, wateringInstructionsRaw: instructionsRaw);

            var c = await PostRawLifecycleExpect201Async(client, WrapPostStages(fx.VarietyId, new DateOnly(2026, 1, 1), stagesJson));
            var u = await PutRawLifecycleExpect200Async(client, c.Id, WrapPutStages(new DateOnly(2026, 6, 1), c.RowVersion, label, stagesJson));

            Guid[] unboundedTextIds = [c.Id, u.Id];
            foreach (var id in unboundedTextIds)
            {
                var detail = await client.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"/api/variety-lifecycles/{id}", _jsonOptions);
                var prodDto = detail!.Stages.Single(s => s.StageOrder == 30);
                var wDto = prodDto.SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions.Single(ca => ca.CareType == "Watering");
                Assert.That(prodDto.TechnicalGuidance, Is.EqualTo(expectedGuidance), label);
                Assert.That(wDto.Instructions, Is.EqualTo(expectedInstructions), label);

                var sqlRoot = await db.VarietyLifecycles.AsNoTracking()
                    .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
                    .SingleAsync(l => l.Id == id);
                var prodSql = sqlRoot.Stages.Single(s => s.StageOrder == 30);
                var wSql = prodSql.SeasonalStages.Single(ss => ss.StageOrder == 10).CareActions.Single(ca => ca.CareType == "Watering");
                Assert.That(prodSql.TechnicalGuidance, Is.EqualTo(expectedGuidance), label);
                Assert.That(wSql.Instructions, Is.EqualTo(expectedInstructions), label);
            }
        }
    }

    [Test]
    public async Task IT_VLC_034_OptionalUpdateReasonWireParity_NormalizesAuditReasonAndRejectsExcessLength()
    {
        var r500 = new string('R', 500);
        var r501 = new string('R', 501);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        (string Label, string ReasonJsonRaw, string ChangeSummary, string? ExpectedAuditReason)[] positiveCases =
        [
            ("B-12.1-U", "__OMIT__", "  Updated protocol  ", "Updated protocol"),
            ("B-12.2-U", "\"   \"", "  Updated protocol  ", "Updated protocol"),
            ("B-12.3-U", JsonSerializer.Serialize(r500), "Different summary", r500),
            ("B-12-BlankSummary", "\"   \"", "   ", null)
        ];

        const string putMeta = "\"protocolName\":\"Coop Protocol\",\"approverTechnicalTitle\":\"Agronomist\",\"approverCredentialRef\":\"CERT-01\",";
        foreach (var (label, reasonJsonRaw, changeSummary, expectedReason) in positiveCases)
        {
            var fx = await SeedVarietyLifecycleFixtureAsync($"MangoB12_{label}");
            using var client = CreateAuthorizedClient(_factory, fx.CoopToken);
            var createJson = BuildMangoTreePostJson(fx.VarietyId, new DateOnly(2026, 1, 1), fx.InventoryItemId)
                .Insert(1, "\"changeSummary\":\"Previous summary\",");
            var v1 = await PostRawLifecycleExpect201Async(client, createJson);
            var reasonField = reasonJsonRaw == "__OMIT__" ? string.Empty : $"\"reason\":{reasonJsonRaw},";
            var putJson = $"{{{putMeta}{reasonField}\"changeSummary\":{JsonSerializer.Serialize(changeSummary)},\"effectiveDate\":\"2026-06-01\",\"rowVersion\":{JsonSerializer.Serialize(v1.RowVersion)},\"stages\":{BuildMangoStagesArrayJson(fx.InventoryItemId)}}}";

            var v2 = await PutRawLifecycleExpect200Async(client, v1.Id, putJson);
            var audit = await db.ChangeHistories.AsNoTracking()
                .SingleAsync(h => h.EntityType == "VarietyLifecycle" && h.EntityId == v2.Id && h.Action == "Update");
            Assert.Multiple(() =>
            {
                Assert.That(audit.Reason, Is.EqualTo(expectedReason), label);
                Assert.That(audit.ChangedBy, Is.EqualTo(fx.CoopRep.UserId), label);
                Assert.That(v2.ChangeSummary, Is.EqualTo(string.IsNullOrWhiteSpace(changeSummary) ? "Previous summary" : changeSummary.Trim()), label);
            });
        }

        // B-12.4-U: 501 'R' rejected with 400 VarietyLifecycle.Reason.TooLong and no writes
        var fxBad = await SeedVarietyLifecycleFixtureAsync("MangoB12_501");
        var v1Bad = await CreateLifecycleViaApiAsync(fxBad.CoopToken, fxBad.VarietyId, new DateOnly(2026, 1, 1), fxBad.InventoryItemId);
        var beforeBad = await CaptureLifecycleSnapshotAsync(fxBad.OrchardId, fxBad.VarietyId);
        using var badClient = CreateAuthorizedClient(_factory, fxBad.Token);
        var badJson = $"{{{putMeta}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":{JsonSerializer.Serialize(v1Bad.RowVersion)},\"reason\":{JsonSerializer.Serialize(r501)},\"stages\":{BuildMangoStagesArrayJson(fxBad.InventoryItemId)}}}";
        using (var resp = await SendRawJsonAsync(badClient, HttpMethod.Put, $"/api/variety-lifecycles/{v1Bad.Id}", badJson))
        using (var doc = await AssertValidationProblemAsync(resp, "B-12.4-U"))
        {
            AssertContainsValidationError(doc.RootElement, "reason", "VarietyLifecycle.Reason.TooLong", "B-12.4-U");
        }

        AssertSnapshotsEqual(beforeBad, await CaptureLifecycleSnapshotAsync(fxBad.OrchardId, fxBad.VarietyId), "B-12.4-U must write nothing");
    }

    [Test]
    public async Task IT_VLC_035_MalformedJsonEmptyNullBodiesAndStrictTypeMismatches_All21VariantsOnPostAndPut()
    {
        var fxPost = await SeedVarietyLifecycleFixtureAsync("MangoB13Post");
        var fxPut = await SeedVarietyLifecycleFixtureAsync("MangoB13Put");
        var v1 = await CreateLifecycleViaApiAsync(fxPut.CoopToken, fxPut.VarietyId, new DateOnly(2026, 1, 1), fxPut.InventoryItemId);
        var beforePost = await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId);
        var beforePut = await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId);

        using var postClient = CreateAuthorizedClient(_factory, fxPost.Token);
        using var putClient = CreateAuthorizedClient(_factory, fxPut.Token);

        const string postMeta = "\"protocolCode\":\"VG-B13\",\"protocolName\":\"Coop Protocol\",\"approverTechnicalTitle\":\"Agronomist\",\"approverCredentialRef\":\"CERT-01\",";
        const string putMeta = "\"protocolName\":\"Coop Protocol\",\"approverTechnicalTitle\":\"Agronomist\",\"approverCredentialRef\":\"CERT-01\",\"changeSummary\":\"B13 check\",";
        (string Id, bool IsPost, string RawBody, string ExpectedField, string ExpectedCode, bool ExpectTypeMsg)[] variants =
        [
            ("B-13.1-P", true, "{ invalid_json }", "", "Common.InvalidJsonFormat", false),
            ("B-13.1-U", false, "{ invalid_json }", "", "Common.InvalidJsonFormat", false),
            ("B-13.2-P", true, "", "", "Common.InvalidInput", false),
            ("B-13.2-U", false, "", "", "Common.InvalidInput", false),
            ("B-13.3-P", true, "null", "", "Common.InvalidInput", false),
            ("B-13.3-U", false, "null", "", "Common.InvalidInput", false),
            ("B-13.4-P", true, $"{{{postMeta}\"varietyId\":[],\"effectiveDate\":\"2026-01-01\",\"stages\":{BuildMangoStagesArrayJson(fxPost.InventoryItemId)}}}", "varietyId", "Common.InvalidInputType", true),
            ("B-13.5-P", true, $"{{{postMeta}\"varietyId\":\"{fxPost.VarietyId}\",\"effectiveDate\":[],\"stages\":{BuildMangoStagesArrayJson(fxPost.InventoryItemId)}}}", "effectiveDate", "Common.InvalidInputType", true),
            ("B-13.5-U", false, $"{{{putMeta}\"effectiveDate\":[],\"rowVersion\":{JsonSerializer.Serialize(v1.RowVersion)},\"stages\":{BuildMangoStagesArrayJson(fxPut.InventoryItemId)}}}", "effectiveDate", "Common.InvalidInputType", true),
            ("B-13.6-P", true, $"{{{postMeta}\"varietyId\":\"{fxPost.VarietyId}\",\"effectiveDate\":\"2026-01-01\",\"stages\":{{}}}}", "stages", "Common.InvalidInputType", true),
            ("B-13.6-U", false, $"{{{putMeta}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":{JsonSerializer.Serialize(v1.RowVersion)},\"stages\":{{}}}}", "stages", "Common.InvalidInputType", true),
            ("B-13.7-P", true, WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPost.InventoryItemId, stage0OrderRaw: "\"10\"")), "stages[0].stageOrder", "Common.InvalidInputType", true),
            ("B-13.7-U", false, WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", BuildMangoStagesArrayJson(fxPut.InventoryItemId, stage0OrderRaw: "\"10\"")), "stages[0].stageOrder", "Common.InvalidInputType", true),
            ("B-13.8-P", true, WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPost.InventoryItemId, wateringCycleRaw: "\"7\"")), "stages[0].seasonalStages[1].careActions[0].cycleIntervalDays", "Common.InvalidInputType", true),
            ("B-13.8-U", false, WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", BuildMangoStagesArrayJson(fxPut.InventoryItemId, wateringCycleRaw: "\"7\"")), "stages[0].seasonalStages[1].careActions[0].cycleIntervalDays", "Common.InvalidInputType", true),
            ("B-13.9-P", true, WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPost.InventoryItemId, wateringQtyRaw: "\"2.5000\"")), "stages[0].seasonalStages[1].careActions[0].defaultQuantity", "Common.InvalidInputType", true),
            ("B-13.9-U", false, WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", BuildMangoStagesArrayJson(fxPut.InventoryItemId, wateringQtyRaw: "\"2.5000\"")), "stages[0].seasonalStages[1].careActions[0].defaultQuantity", "Common.InvalidInputType", true),
            ("B-13.10-P", true, WrapPostStages(fxPost.VarietyId, new DateOnly(2026, 1, 1), BuildMangoStagesArrayJson(fxPost.InventoryItemId, stage0NameRaw: "[]")), "stages[0].stageName", "Common.InvalidInputType", true),
            ("B-13.10-U", false, WrapPutStages(new DateOnly(2026, 6, 1), v1.RowVersion, "r", BuildMangoStagesArrayJson(fxPut.InventoryItemId, stage0NameRaw: "[]")), "stages[0].stageName", "Common.InvalidInputType", true),
            ("B-13.11-U", false, $"{{{putMeta}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":[],\"stages\":{BuildMangoStagesArrayJson(fxPut.InventoryItemId)}}}", "rowVersion", "Common.InvalidInputType", true),
            ("B-13.12-U", false, $"{{{putMeta}\"effectiveDate\":\"2026-06-01\",\"rowVersion\":{JsonSerializer.Serialize(v1.RowVersion)},\"reason\":[],\"stages\":{BuildMangoStagesArrayJson(fxPut.InventoryItemId)}}}", "reason", "Common.InvalidInputType", true)
        ];

        foreach (var (id, isPost, rawBody, field, code, expectTypeMsg) in variants)
        {
            using var resp = await SendRawJsonAsync(isPost ? postClient : putClient, isPost ? HttpMethod.Post : HttpMethod.Put, isPost ? "/api/variety-lifecycles" : $"/api/variety-lifecycles/{v1.Id}", rawBody);
            using var doc = await AssertValidationProblemAsync(resp, id);
            AssertContainsValidationError(doc.RootElement, field, code, id, expectTypeMsg ? "The value has an invalid type." : null);
            var errorsObj = doc.RootElement.GetProperty("errors");
            Assert.That(errorsObj.TryGetProperty("command", out _), Is.False, id);
            Assert.That(errorsObj.TryGetProperty("request", out _), Is.False, id);
        }

        AssertSnapshotsEqual(beforePost, await CaptureLifecycleSnapshotAsync(fxPost.OrchardId, fxPost.VarietyId), "IT-VLC-035 POST must write nothing");
        AssertSnapshotsEqual(beforePut, await CaptureLifecycleSnapshotAsync(fxPut.OrchardId, fxPut.VarietyId), "IT-VLC-035 PUT must write nothing");
    }

    #endregion

    #region Shared Helpers & Interceptors

    private static HttpClient CreateAuthorizedClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<HttpResponseMessage> SendRawJsonAsync(HttpClient client, HttpMethod method, string url, string rawJson)
    {
        using var content = new StringContent(rawJson, Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(method, url) { Content = content };
        return await client.SendAsync(request);
    }

    private static string SelectDistinctStaleToken(byte[] liveBytes)
    {
        var primaryBytes = Convert.FromBase64String(_primaryStaleToken);
        var selected = primaryBytes.SequenceEqual(liveBytes) ? _fallbackStaleToken : _primaryStaleToken;
        Assert.That(Convert.FromBase64String(selected).SequenceEqual(liveBytes), Is.False);
        return selected;
    }

    private async Task<byte[]> GetPlantRowVersionBytesAsync(Guid plantId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.Plants.AsNoTracking().SingleAsync(p => p.Id == plantId)).RowVersion;
    }

    private async Task<string> GetPlantRowVersionBase64Async(Guid plantId) =>
        Convert.ToBase64String(await GetPlantRowVersionBytesAsync(plantId));

    private static async Task<JsonDocument> AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode,
        string? contextLabel = null)
    {
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), contextLabel);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo(_problemJsonMediaType), contextLabel);

        var body = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.That(root.GetProperty("type").GetString(), Is.EqualTo(_rfc9457Type), contextLabel);
        Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)expectedStatus), contextLabel);
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode), contextLabel);
        Assert.That(root.TryGetProperty("traceId", out var traceIdProp) && !string.IsNullOrWhiteSpace(traceIdProp.GetString()), Is.True, contextLabel);
        return doc;
    }

    private static async Task<JsonDocument> AssertValidationProblemAsync(HttpResponseMessage response, string? contextLabel = null) =>
        await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed", contextLabel);

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response,
        string expectedField,
        string expectedCode,
        string? contextLabel = null)
    {
        using var doc = await AssertValidationProblemAsync(response, contextLabel);
        AssertContainsValidationError(doc.RootElement, expectedField, expectedCode, contextLabel);
    }

    private static void AssertContainsValidationError(
        JsonElement problemRoot,
        string expectedField,
        string expectedCode,
        string? contextLabel = null,
        string? expectedMessage = null)
    {
        Assert.That(problemRoot.TryGetProperty("errors", out var errorsProp) && errorsProp.ValueKind == JsonValueKind.Object, Is.True, contextLabel);
        Assert.That(errorsProp.TryGetProperty(expectedField, out _), Is.True, $"{contextLabel}: missing errors[{expectedField}]");

        Assert.That(problemRoot.TryGetProperty("validationErrors", out var validationErrorsProp) && validationErrorsProp.ValueKind == JsonValueKind.Array, Is.True, contextLabel);
        var matched = validationErrorsProp.EnumerateArray().Any(item =>
            string.Equals(item.GetProperty("field").GetString(), expectedField, StringComparison.Ordinal) &&
            string.Equals(item.GetProperty("code").GetString(), expectedCode, StringComparison.Ordinal) &&
            (expectedMessage is null || string.Equals(item.GetProperty("message").GetString(), expectedMessage, StringComparison.Ordinal)));

        Assert.That(matched, Is.True, $"{contextLabel}: expected validationErrors item ({expectedField}, {expectedCode}) not found");
    }

    private static void AssertDoesNotContainValidationCode(JsonElement problemRoot, string forbiddenCode, string? contextLabel = null)
    {
        if (!problemRoot.TryGetProperty("validationErrors", out var validationErrorsProp) || validationErrorsProp.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var found = validationErrorsProp.EnumerateArray()
            .Any(item => string.Equals(item.GetProperty("code").GetString(), forbiddenCode, StringComparison.Ordinal));
        Assert.That(found, Is.False, $"{contextLabel}: unexpected code {forbiddenCode}");
    }

    private async Task RunPlantInformationSaveRaceAsync(
        Func<HttpClient, SeededPlant, string, Guid, Task> winnerAction,
        Func<ApplicationDbContext, SeededPlant, Guid, Task> verifySql)
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var altVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var liveRowVersion = await GetPlantRowVersionBase64Async(seeded.PlantId);

        var interceptor = new PlantInformationTestInterceptor();
        var triggered = 0;

        using var isolatedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(interceptor);
            });
        });

        using var loserClient = CreateAuthorizedClient(isolatedFactory, owner.Token);
        using var winnerClient = CreateAuthorizedClient(_factory, owner.Token);

        interceptor.OnBeforeUpdateAsync = async cmd =>
        {
            if (cmd.Parameters.Cast<DbParameter>().All(p => !Equals(p.Value, seeded.PlantId)))
            {
                return;
            }

            if (Interlocked.Exchange(ref triggered, 1) == 0)
            {
                await winnerAction(winnerClient, seeded, liveRowVersion, altVarietyId);
            }
        };

        var loserReq = new UpdatePlantInformationRequest(seeded.VarietyId, PlantSpatialSeeder.VietnamToday().AddDays(-2), "Loser update", liveRowVersion);
        using var loserResp = await loserClient.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", loserReq);

        Assert.That(triggered, Is.EqualTo(1));
        await AssertProblemDetailsAsync(loserResp, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await verifySql(db, seeded, altVarietyId);
    }

    private async Task<VarietyLifecycleFixture> SeedVarietyLifecycleFixtureAsync(string varietyPrefix, string productCategory = "Fertilizer")
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var coopRep = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchard = MemberOrchard.Create($"Orchard {suffix}", $"Address {suffix}", ownerId: owner.UserId);
        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var varietyName = varietyPrefix.Contains('_', StringComparison.Ordinal) ? varietyPrefix : $"{varietyPrefix}_{suffix}";
        var variety = Variety.Create(fruitType.Id, varietyName);

        var regCode = $"REG-{suffix}".ToUpperInvariant();
        var productName = $"Organic {productCategory} {suffix}";
        var product = InputProduct.Create(
            productName,
            productCategory,
            "Bag 25kg",
            registrationCode: regCode,
            vietGapPermittedStatus: VietGapPermittedStatus.Permitted,
            preHarvestIntervalDays: 7);

        await db.AddRangeAsync(orchard, fruitType, variety, product);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{suffix}".ToUpperInvariant();
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
#endif
        await db.SaveChangesAsync();

        return new VarietyLifecycleFixture(owner, coopRep, orchard.Id, variety.Id, product.Id, regCode, productName);
    }

    private async Task<VarietyLifecycleZoneFixture> SeedVarietyLifecycleWithZoneAndPlantAsync()
    {
        var fx = await SeedVarietyLifecycleFixtureAsync("MangoSeason", productCategory: "Pesticide");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var orchard = await db.MemberOrchards.SingleAsync(o => o.Id == fx.OrchardId);
        var orchardBoundary = _geometryFactory.CreatePolygon([
            new Coordinate(106.5, 10.7), new Coordinate(106.8, 10.7), new Coordinate(106.8, 11.0),
            new Coordinate(106.5, 11.0), new Coordinate(106.5, 10.7)
        ]);
        orchard.UpdateBoundary(orchardBoundary);

        var zonePolygon = _geometryFactory.CreatePolygon([
            new Coordinate(106.6, 10.8), new Coordinate(106.7, 10.8), new Coordinate(106.7, 10.9),
            new Coordinate(106.6, 10.9), new Coordinate(106.6, 10.8)
        ]);
        var zone = Zone.Create(fx.OrchardId, "Reference Zone", zonePolygon);
        var row = PlantingRow.Create(zone.Id, "Row 1",
            _geometryFactory.CreateLineString([new Coordinate(106.62, 10.82), new Coordinate(106.68, 10.88)]));
        var pos = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.65, 10.85)));
        var plant = Plant.Create(pos.Id, fx.VarietyId, today.AddDays(-10), today).Value;

        await db.AddRangeAsync(zone, row, pos, plant);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-01";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-01";
#endif
        await db.SaveChangesAsync();

        return new VarietyLifecycleZoneFixture(fx.Owner, fx.CoopRep, fx.OrchardId, zone.Id, fx.VarietyId, fx.InventoryItemId);
    }

    private async Task<Guid> SeedNamedVarietyAsync(string varietyName)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, varietyName);
        await db.AddRangeAsync(fruitType, variety);
#if !NAME_KEY_DROP
        var suffix = Guid.NewGuid().ToString("N")[..8];
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
#endif
        await db.SaveChangesAsync();
        return variety.Id;
    }

    private async Task<CreateVarietyLifecycleResponse> CreateLifecycleViaApiAsync(
        string token,
        Guid varietyId,
        DateOnly effectiveDate,
        Guid inputProductId,
        IReadOnlyList<Guid>? designatedOrchardIds = null,
        LifecycleProductCare? productCare = null)
    {
        using var client = CreateAuthorizedClient(_factory, token);
        var postJson = BuildMangoTreePostJson(
            varietyId, effectiveDate, inputProductId, designatedOrchardIds: designatedOrchardIds, productCare: productCare);
        return await PostRawLifecycleExpect201Async(client, postJson);
    }

    private async Task<VarietyLifecycleDetailResponse> UpdateLifecycleViaApiAsync(
        string token,
        Guid lifecycleId,
        string rowVersion,
        DateOnly effectiveDate,
        string? reason,
        string stagesArrayJson,
        IReadOnlyList<Guid>? designatedOrchardIds = null)
    {
        using var client = CreateAuthorizedClient(_factory, token);
        var putJson = BuildLifecyclePutJson(effectiveDate, rowVersion, reason, stagesArrayJson, designatedOrchardIds);
        return await PutRawLifecycleExpect200Async(client, lifecycleId, putJson);
    }

    private static async Task<CreateVarietyLifecycleResponse> PostRawLifecycleExpect201Async(HttpClient client, string rawJson)
    {
        using var resp = await SendRawJsonAsync(client, HttpMethod.Post, "/api/variety-lifecycles", rawJson);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created), await resp.Content.ReadAsStringAsync());
        var dto = await resp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(_jsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(Convert.FromBase64String(dto!.RowVersion).Length, Is.EqualTo(8));
        return dto;
    }

    private static async Task<VarietyLifecycleDetailResponse> PutRawLifecycleExpect200Async(HttpClient client, Guid lifecycleId, string rawJson)
    {
        using var resp = await SendRawJsonAsync(client, HttpMethod.Put, $"/api/variety-lifecycles/{lifecycleId}", rawJson);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK), await resp.Content.ReadAsStringAsync());
        var dto = await resp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(_jsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(Convert.FromBase64String(dto!.RowVersion).Length, Is.EqualTo(8));
        return dto;
    }

    private async Task AssertRootTokenMatchesSqlAsync(Guid lifecycleId, string base64RowVersion)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var root = await db.VarietyLifecycles.AsNoTracking().SingleAsync(l => l.Id == lifecycleId);
        Assert.That(Convert.ToBase64String(root.RowVersion), Is.EqualTo(base64RowVersion));
    }

    private async Task AssertCrossParentOrdersInSqlAsync(Guid lifecycleId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var root = await db.VarietyLifecycles.AsNoTracking()
            .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages)
            .SingleAsync(l => l.Id == lifecycleId);
        Assert.That(root.Stages, Has.Count.EqualTo(2));
        var young = root.Stages.Single(s => s.StageOrder == 10);
        var prod = root.Stages.Single(s => s.StageOrder == 30);
        Assert.That(young.SeasonalStages.Single().StageOrder, Is.EqualTo(10));
        Assert.That(young.SeasonalStages.Single().LifecycleStageId, Is.EqualTo(young.Id));
        Assert.That(prod.SeasonalStages.Any(ss => ss.StageOrder == 10 && ss.LifecycleStageId == prod.Id), Is.True);
    }

    private async Task<LifecycleSnapshot> CaptureLifecycleSnapshotAsync(Guid orchardId, Guid varietyId)
    {
        _ = orchardId;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roots = await db.VarietyLifecycles.AsNoTracking()
            .Where(l => l.VarietyId == varietyId)
            .OrderBy(l => l.Version)
            .Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).ThenInclude(ss => ss.CareActions)
            .ToListAsync();

        var rootIds = roots.Select(r => r.Id).ToList();
        var audits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "VarietyLifecycle" && rootIds.Contains(h.EntityId))
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .ToListAsync();

        var serialized = JsonSerializer.Serialize(new
        {
            roots = roots.Select(r => new
            {
                r.Id,
                r.Version,
                r.EffectiveDate,
                r.IsCurrent,
                rv = Convert.ToBase64String(r.RowVersion),
                stages = r.Stages.OrderBy(s => s.StageOrder).Select(s => new
                {
                    s.Id,
                    s.StageOrder,
                    s.StageName,
                    s.TechnicalGuidance,
                    seasonal = s.SeasonalStages.OrderBy(ss => ss.StageOrder).Select(ss => new
                    {
                        ss.Id,
                        ss.StageOrder,
                        ss.StageName,
                        actions = ss.CareActions.OrderBy(ca => ca.CareType).ThenBy(ca => ca.Id).Select(ca => new
                        {
                            ca.Id,
                            ca.CareType,
                            ca.Recurrence,
                            ca.CycleIntervalDays,
                            ca.Milestone,
                            ca.Instructions,
                            ca.DefaultInputProductId,
                            ca.DefaultQuantity
                        })
                    })
                })
            }),
            audits = audits.Select(a => new { a.Id, a.EntityId, a.Action, a.OldValues, a.NewValues, a.Reason, a.ChangedBy, a.ChangedAt })
        });

        return new LifecycleSnapshot(serialized);
    }

    private static void AssertSnapshotsEqual(LifecycleSnapshot expected, LifecycleSnapshot actual, string message) =>
        Assert.That(actual.SerializedState, Is.EqualTo(expected.SerializedState), message);

    private static string BuildMangoTreePostJson(
        Guid varietyId,
        DateOnly effectiveDate,
        Guid inputProductId,
        string? defaultQuantityRaw = null,
        string? overrideFirstStageSeasonalJson = null,
        IReadOnlyList<Guid>? designatedOrchardIds = null,
        LifecycleProductCare? productCare = null)
    {
        var care = productCare ?? _wateringCare;
        var stagesJson = BuildMangoStagesArrayJson(
            inputProductId,
            stage0SeasonalRaw: overrideFirstStageSeasonalJson,
            wateringCareTypeRaw: JsonSerializer.Serialize(care.CareType),
            wateringCycleRaw: care.CycleIntervalDays.ToString(CultureInfo.InvariantCulture),
            wateringInstructionsRaw: JsonSerializer.Serialize(care.Instructions),
            wateringQtyRaw: defaultQuantityRaw ?? care.DefaultQuantityRaw);
        return WrapPostStages(varietyId, effectiveDate, stagesJson, designatedOrchardIds);
    }

    private static string WrapPostStages(
        Guid varietyId,
        DateOnly effectiveDate,
        string stagesJson,
        IReadOnlyList<Guid>? designatedOrchardIds = null)
    {
        var protocolCode = $"VG-{varietyId:N}"[..16].ToUpperInvariant();
        var scopeExtra = designatedOrchardIds is { Count: > 0 }
            ? $",\"scopeType\":\"DesignatedOrchards\",\"designatedOrchardIds\":{JsonSerializer.Serialize(designatedOrchardIds)}"
            : string.Empty;
        return $"{{\"varietyId\":\"{varietyId}\",\"protocolCode\":{JsonSerializer.Serialize(protocolCode)},\"protocolName\":\"Cooperative VietGAP Protocol\",\"approverTechnicalTitle\":\"Chief Agronomist\",\"approverCredentialRef\":\"CERT-01\",\"effectiveDate\":\"{effectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}\"{scopeExtra},\"stages\":{stagesJson}}}";
    }

    private static string WrapPutStages(DateOnly effectiveDate, string rowVersion, string? reason, string stagesJson) =>
        BuildLifecyclePutJson(effectiveDate, rowVersion, reason, stagesJson);

    private static string BuildLifecyclePutJson(
        DateOnly effectiveDate,
        string rowVersion,
        string? reason,
        string stagesArrayJson,
        IReadOnlyList<Guid>? designatedOrchardIds = null)
    {
        var reasonJson = reason is null ? "null" : JsonSerializer.Serialize(reason);
        var changeSummaryJson = string.IsNullOrWhiteSpace(reason) ? "\"Protocol update\"" : JsonSerializer.Serialize(reason.Trim());
        var scopeExtra = designatedOrchardIds is { Count: > 0 }
            ? $",\"scopeType\":\"DesignatedOrchards\",\"designatedOrchardIds\":{JsonSerializer.Serialize(designatedOrchardIds)}"
            : string.Empty;
        return $"{{\"effectiveDate\":\"{effectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}\",\"rowVersion\":{JsonSerializer.Serialize(rowVersion)},\"reason\":{reasonJson},\"protocolName\":\"Cooperative VietGAP Protocol\",\"approverTechnicalTitle\":\"Chief Agronomist\",\"approverCredentialRef\":\"CERT-02\",\"changeSummary\":{changeSummaryJson}{scopeExtra},\"stages\":{stagesArrayJson}}}";
    }

    private static string BuildReplacementTreeJson(
        string stageName,
        string seasonalName,
        Guid inputProductId,
        LifecycleProductCare? productCare = null)
    {
        var care = productCare ?? _wateringCare;
        return $$"""
        [
          {
            "stageOrder": 30,
            "stageName": {{JsonSerializer.Serialize(stageName)}},
            "technicalGuidance": "Updated guidance",
            "seasonalStages": [
              {
                "stageOrder": 10,
                "stageName": {{JsonSerializer.Serialize(seasonalName)}},
                "careActions": [
                  {
                    "careType": {{JsonSerializer.Serialize(care.CareType)}},
                    "recurrence": "Recurring",
                    "cycleIntervalDays": {{care.CycleIntervalDays.ToString(CultureInfo.InvariantCulture)}},
                    "milestone": null,
                    "instructions": {{JsonSerializer.Serialize(care.Instructions)}},
                    "defaultInputProductId": "{{inputProductId}}",
                    "defaultQuantity": {{care.DefaultQuantityRaw}}
                  }
                ]
              }
            ]
          }
        ]
        """;
    }

    private static string BuildCrossParentSameOrderStagesJson(Guid inputProductId)
    {
        return $$"""
        [
          {
            "stageOrder": 30,
            "stageName": "Productive tree",
            "seasonalStages": [
              {
                "stageOrder": 10,
                "stageName": "Vegetative",
                "careActions": [
                  {
                    "careType": "Watering",
                    "recurrence": "Recurring",
                    "cycleIntervalDays": 7,
                    "milestone": null,
                    "defaultInputProductId": "{{inputProductId}}",
                    "defaultQuantity": 2.5000
                  }
                ]
              },
              {
                "stageOrder": 20,
                "stageName": "Harvest",
                "careActions": []
              }
            ]
          },
          {
            "stageOrder": 10,
            "stageName": "Young tree",
            "seasonalStages": [
              {
                "stageOrder": 10,
                "stageName": "Seedling",
                "careActions": []
              }
            ]
          }
        ]
        """;
    }

    private static string BuildMangoStagesArrayJson(
        Guid inventoryItemId,
        string stage0OrderRaw = "30",
        string stage0NameRaw = "\"Productive tree\"",
        string stage0GuidanceRaw = "\"Monitor fruiting moisture\"",
        bool omitStage0Seasonal = false,
        string? stage0SeasonalRaw = null,
        string stage1OrderRaw = "10",
        string harvestOrderRaw = "20",
        string vegOrderRaw = "10",
        string vegNameRaw = "\"Vegetative\"",
        bool omitVegCareActions = false,
        string? vegCareActionsRaw = null,
        string wateringCareTypeRaw = "\"Watering\"",
        string wateringRecurrenceRaw = "\"Recurring\"",
        string wateringCycleRaw = "7",
        string wateringMilestoneRaw = "null",
        string wateringInstructionsRaw = "\"" + _wateringInstructions + "\"",
        string? wateringInvIdRaw = null,
        string? wateringQtyRaw = null)
    {
        var resolvedInvRaw = wateringInvIdRaw ?? $"\"{inventoryItemId}\"";
        var resolvedQtyRaw = wateringQtyRaw ?? "2.5000";

        var wateringFields = new List<string>();
        if (wateringCareTypeRaw != "__OMIT__")
        {
            wateringFields.Add($"\"careType\":{wateringCareTypeRaw}");
        }

        if (wateringRecurrenceRaw != "__OMIT__")
        {
            wateringFields.Add($"\"recurrence\":{wateringRecurrenceRaw}");
        }

        if (wateringCycleRaw != "__OMIT__")
        {
            wateringFields.Add($"\"cycleIntervalDays\":{wateringCycleRaw}");
        }

        if (wateringMilestoneRaw != "__OMIT__")
        {
            wateringFields.Add($"\"milestone\":{wateringMilestoneRaw}");
        }

        if (wateringInstructionsRaw != "__OMIT__")
        {
            wateringFields.Add($"\"instructions\":{wateringInstructionsRaw}");
        }

        if (resolvedInvRaw != "__OMIT__")
        {
            wateringFields.Add($"\"defaultInputProductId\":{resolvedInvRaw}");
        }

        if (resolvedQtyRaw != "__OMIT__")
        {
            wateringFields.Add($"\"defaultQuantity\":{resolvedQtyRaw}");
        }

        var wateringObj = "{" + string.Join(",", wateringFields) + "}";
        const string pruningObj = "{\"careType\":\"Pruning\",\"recurrence\":\"OneTime\",\"cycleIntervalDays\":null,\"milestone\":\"Day 14\",\"instructions\":null,\"defaultInputProductId\":null,\"defaultQuantity\":null}";
        var resolvedVegCareActions = vegCareActionsRaw ?? $"[{wateringObj},{pruningObj}]";

        var vegFields = new List<string>();
        if (vegOrderRaw != "__OMIT__")
        {
            vegFields.Add($"\"stageOrder\":{vegOrderRaw}");
        }

        if (vegNameRaw != "__OMIT__")
        {
            vegFields.Add($"\"stageName\":{vegNameRaw}");
        }

        if (!omitVegCareActions)
        {
            vegFields.Add($"\"careActions\":{resolvedVegCareActions}");
        }

        var vegObj = "{" + string.Join(",", vegFields) + "}";
        var harvestObj = $"{{\"stageOrder\":{harvestOrderRaw},\"stageName\":\"Harvest\",\"careActions\":[]}}";
        var resolvedSeasonal = stage0SeasonalRaw ?? $"[{harvestObj},{vegObj}]";

        var stage0Fields = new List<string>();
        if (stage0OrderRaw != "__OMIT__")
        {
            stage0Fields.Add($"\"stageOrder\":{stage0OrderRaw}");
        }

        if (stage0NameRaw != "__OMIT__")
        {
            stage0Fields.Add($"\"stageName\":{stage0NameRaw}");
        }

        if (stage0GuidanceRaw != "__OMIT__")
        {
            stage0Fields.Add($"\"technicalGuidance\":{stage0GuidanceRaw}");
        }

        if (!omitStage0Seasonal)
        {
            stage0Fields.Add($"\"seasonalStages\":{resolvedSeasonal}");
        }

        var stage0Obj = "{" + string.Join(",", stage0Fields) + "}";
        var stage1Obj = $"{{\"stageOrder\":{stage1OrderRaw},\"stageName\":\"Young tree\",\"technicalGuidance\":null,\"seasonalStages\":[]}}";
        return $"[{stage0Obj},{stage1Obj}]";
    }

    private static List<LifecycleEndpointSpec> BuildLifecycleRequests(
        Guid lifecycleId,
        Guid varietyId,
        Guid orchardId,
        string postJson,
        string putJson)
    {
        var adjustmentId = Guid.NewGuid();
        return
        [
            new(() => new HttpRequestMessage(HttpMethod.Post, "/api/variety-lifecycles")
            {
                Content = new StringContent(postJson, Encoding.UTF8, "application/json")
            }, Roles.CooperativeRepresentative),
            new(() => new HttpRequestMessage(HttpMethod.Put, $"/api/variety-lifecycles/{lifecycleId}")
            {
                Content = new StringContent(putJson, Encoding.UTF8, "application/json")
            }, Roles.CooperativeRepresentative),
            new(() => new HttpRequestMessage(HttpMethod.Get, $"/api/variety-lifecycles/{lifecycleId}")),
            new(() => new HttpRequestMessage(HttpMethod.Get, $"/api/variety-lifecycles/current?varietyId={varietyId}")),
            new(() => new HttpRequestMessage(HttpMethod.Get, "/api/variety-lifecycles?pageNumber=1&pageSize=20")),
            new(() => new HttpRequestMessage(HttpMethod.Get, $"/api/variety-lifecycles/{lifecycleId}/versions")),
            new(() => new HttpRequestMessage(HttpMethod.Post, $"/api/variety-lifecycles/{lifecycleId}/acknowledge-adoption?memberOrchardId={orchardId}"),
                Roles.OrchardOwner),
            new(() => new HttpRequestMessage(HttpMethod.Get, "/api/variety-lifecycles/exceptions"), Roles.CooperativeRepresentative),
            new(() => new HttpRequestMessage(HttpMethod.Post, $"/api/variety-lifecycles/exceptions/{adjustmentId}/review")
            {
                Content = JsonContent.Create(new ReviewProtocolExceptionRequest("Approve", "Reviewed exception", "CERT-01"))
            }, Roles.CooperativeRepresentative)
        ];
    }

    private static void AssertOpenApiOperation(
        JsonElement paths,
        string path,
        string verb,
        bool expectRequestBody,
        string successStatus,
        bool expectSuccessBody)
    {
        Assert.That(paths.TryGetProperty(path, out var pathObj), Is.True, path);
        Assert.That(pathObj.TryGetProperty(verb, out var opObj), Is.True, $"{verb} {path}");
        Assert.That(opObj.TryGetProperty("security", out var secProp) && secProp.ValueKind == JsonValueKind.Array, Is.True, $"{verb} {path} security");
        var hasBearer = secProp.EnumerateArray().Any(req => req.TryGetProperty("Bearer", out _));
        Assert.That(hasBearer, Is.True, $"{verb} {path} Bearer security");

        Assert.That(opObj.TryGetProperty("requestBody", out _), Is.EqualTo(expectRequestBody), $"{verb} {path} requestBody");

        var responses = opObj.GetProperty("responses");
        Assert.That(responses.TryGetProperty(successStatus, out var okResp), Is.True, $"{verb} {path} {successStatus}");
        if (expectSuccessBody)
        {
            Assert.That(okResp.GetProperty("content").TryGetProperty("application/json", out _), Is.True, $"{verb} {path} {successStatus} content");
        }

        foreach (var errCode in _expectedOpenApiErrorStatuses)
        {
            if (responses.TryGetProperty(errCode, out var errResp) && errResp.TryGetProperty("content", out var errContent))
            {
                Assert.That(errContent.TryGetProperty(_problemJsonMediaType, out _), Is.True, $"{verb} {path} {errCode}");
            }
        }
    }

    private static readonly string[] _expectedOpenApiErrorStatuses = ["400", "401", "403", "404", "409"];

    private sealed record LifecycleEndpointSpec(Func<HttpRequestMessage> BuildRequest, string? RequiredRole = null);

    private sealed record LifecycleSnapshot(string SerializedState);

    private sealed record LifecycleProductCare(
        string CareType, int CycleIntervalDays, string DefaultQuantityRaw, string Instructions);

    private sealed record VarietyLifecycleFixture(
        (string Token, string Username, string Email, string Password, Guid UserId) Owner,
        (string Token, string Username, string Email, string Password, Guid UserId) CoopRep,
        Guid OrchardId,
        Guid VarietyId,
        Guid InventoryItemId,
        string ProductRegistrationCode,
        string ProductName)
    {
        public string CoopToken => CoopRep.Token;
        public string Token => CoopRep.Token;
    }

    private sealed record VarietyLifecycleZoneFixture(
        (string Token, string Username, string Email, string Password, Guid UserId) Owner,
        (string Token, string Username, string Email, string Password, Guid UserId) CoopRep,
        Guid OrchardId,
        Guid ZoneId,
        Guid VarietyId,
        Guid InventoryItemId)
    {
        public string CoopToken => CoopRep.Token;
    }

    private sealed class SqlCaptureInterceptor : DbCommandInterceptor
    {
        private readonly List<string> _selects = [];

        public IReadOnlyList<string> CapturedSelects
        {
            get
            {
                lock (_selects)
                {
                    return [.. _selects];
                }
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            lock (_selects)
            {
                _selects.Add(command.CommandText);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            lock (_selects)
            {
                _selects.Add(command.CommandText);
            }

            return base.ReaderExecuting(command, eventData, result);
        }
    }

    private sealed class PositionSaveRaceBarrierInterceptor(Guid targetPositionId, int expectedParticipants)
        : SaveChangesInterceptor, IDisposable
    {
        private readonly SemaphoreSlim _commitGate = new(1, 1);
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ConditionalWeakTable<DbContext, object> _heldLocks = [];
        private int _arrivedCount;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var context = eventData.Context;
            if (context is null || !context.ChangeTracker.Entries<Plant>().Any(e => e.Entity.PlantPositionId == targetPositionId))
            {
                return await base.SavingChangesAsync(eventData, result, cancellationToken);
            }

            if (Interlocked.Increment(ref _arrivedCount) >= expectedParticipants)
            {
                _bothArrived.TrySetResult();
            }

            await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            await _commitGate.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            _heldLocks.AddOrUpdate(context, new object());
            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            ReleaseIfHeld(eventData.Context);
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }

        public override Task SaveChangesFailedAsync(
            DbContextErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            ReleaseIfHeld(eventData.Context);
            return base.SaveChangesFailedAsync(eventData, cancellationToken);
        }

        private void ReleaseIfHeld(DbContext? context)
        {
            if (context is not null && _heldLocks.Remove(context))
            {
                _commitGate.Release();
            }
        }

        public void Dispose() => _commitGate.Dispose();
    }

    private sealed class LifecycleConcurrencyGate(int expectedCount)
    {
        private readonly TaskCompletionSource _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public Task SignalAndWaitAsync(CancellationToken ct)
        {
            if (Interlocked.Increment(ref _arrived) >= expectedCount)
            {
                _tcs.TrySetResult();
            }

            return _tcs.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        }
    }

    private sealed class GatedVarietyLifecycleRepository(
        IVarietyLifecycleRepository inner,
        LifecycleConcurrencyGate? createGate = null,
        Guid? targetVarietyId = null,
        LifecycleConcurrencyGate? updateGate = null,
        Guid? targetLifecycleId = null) : IVarietyLifecycleRepository
    {
        public Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            inner.GetByIdAsync(id, ct);

        public async Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default)
        {
            var res = await inner.GetWithStagesByIdAsync(id, ct);
            if (updateGate is not null && targetLifecycleId == id)
            {
                await updateGate.SignalAndWaitAsync(ct);
            }

            return res;
        }

        public Task<VarietyLifecycle?> GetCurrentByVarietyAsync(Guid varietyId, CancellationToken ct = default) =>
            inner.GetCurrentByVarietyAsync(varietyId, ct);

        public async Task<bool> ExistsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
        {
            var exists = await inner.ExistsByVarietyAsync(varietyId, ct);
            if (createGate is not null && targetVarietyId == varietyId)
            {
                await createGate.SignalAndWaitAsync(ct);
            }

            return exists;
        }

        public Task<bool> ExistsVersionAsync(Guid varietyId, int version, CancellationToken ct = default) =>
            inner.ExistsVersionAsync(varietyId, version, ct);

        public Task<IReadOnlyList<VarietyLifecycle>> GetDueScheduledVersionsAsync(DateOnly todayInVietnam, CancellationToken ct = default) =>
            inner.GetDueScheduledVersionsAsync(todayInVietnam, ct);

        public Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default) =>
            inner.AddAsync(lifecycle, ct);

        public void TrackDraftStageReplacement(VarietyLifecycle lifecycle) =>
            inner.TrackDraftStageReplacement(lifecycle);

        public void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion) =>
            inner.SetOriginalRowVersion(lifecycle, rowVersion);
    }

    private sealed class InvalidActorHistoryRepository(ApplicationDbContext db) : IChangeHistoryRepository
    {
        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var broken = ChangeHistory.Create(
                history.EntityType,
                history.EntityId,
                history.Action,
                history.ChangedFields,
                history.OldValues,
                history.NewValues,
                history.Reason,
                Guid.NewGuid(),
                history.ActorType,
                history.ChangedAt,
                history.ClientIp);
            return db.ChangeHistories.AddAsync(broken, ct).AsTask();
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default) =>
            db.ChangeHistories.AddRangeAsync(histories, ct);
    }

    #endregion
}
