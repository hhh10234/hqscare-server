using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class PlantInformationIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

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
    public async Task UpdateInformation_Unauthenticated_Returns401()
    {
        var plantId = Guid.NewGuid();
        var request = new
        {
            varietyId = Guid.NewGuid(),
            plantingDate = "2026-10-15",
            notes = "Test notes",
            rowVersion = "AQIDBAUGBwg="
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{plantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task UpdateInformation_ForbiddenRole_Returns403()
    {
        // Admin user has role CooperativeRepresentative, which is forbidden on PlantsController (requires OrchardOwner).
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var plantId = Guid.NewGuid();
        var request = new
        {
            varietyId = Guid.NewGuid(),
            plantingDate = "2026-10-15",
            notes = "Updated notes",
            rowVersion = "AQIDBAUGBwg="
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{plantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task UpdateInformation_NonExistentPlant_Returns404WithProblemDetails()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var plantId = Guid.NewGuid();
        var request = new
        {
            varietyId = Guid.NewGuid(),
            plantingDate = "2026-10-15",
            notes = "Updated notes",
            rowVersion = "AQIDBAUGBwg="
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{plantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.NotFound"));
    }

    [Test]
    public async Task UpdateInformation_MissingRequiredFields_Returns400WithProblemDetails()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var plantId = Guid.NewGuid();
        var request = new
        {
            notes = "Only notes provided"
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{plantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.Multiple(() =>
        {
            Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(doc.RootElement.TryGetProperty("validationErrors", out var valErrors), Is.True);
            Assert.That(valErrors.GetArrayLength(), Is.GreaterThanOrEqualTo(1));
        });
    }

    [Test]
    public async Task UpdateInformation_WhenForeignOrchard_Returns404NotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerB.Token);

        var request = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Attempting to update another owner's plant",
            rowVersion = "AQIDBAUGBwg="
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task UpdateInformation_WhenInactiveOrchard_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p = await db.Plants.AsNoTracking().SingleAsync(x => x.Id == seeded.PlantId);
            rowVersion = Convert.ToBase64String(p.RowVersion);
        }

        var request = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Update on inactive orchard",
            rowVersion
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.OrchardInactive"));
    }

    [Test]
    public async Task UpdateInformation_WhenTerminalPlant_Returns409Conflict_WhileGETReturns200()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        // GET still returns 200 OK for terminal plant
        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        var request = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Attempting to edit dead/removed tree",
            rowVersion = detail!.RowVersion
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var content = await putResponse.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.CannotChangeTerminalPlant"));
    }

    [Test]
    public async Task UpdateInformation_Roundtrip_GET16_PUT10_ReturnsCommittedRowVersionAndAllowsNextWrite()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        // 1. GET 16 fields
        var getResponse1 = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(getResponse1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var getContent = await getResponse1.Content.ReadAsStringAsync();
        using var getDoc = JsonDocument.Parse(getContent);
        var getProps = getDoc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var expectedGet16 = new[]
        {
            "id", "rowVersion", "location", "varietyId", "varietyName",
            "plantingDate", "lifecycleStatus", "isEnded", "statusEffectiveDate", "statusReason",
            "notes", "replacesPlantId", "statusHistory", "positionHistory", "positionHistoryCount", "linkedHistory"
        };
        Assert.Multiple(() =>
        {
            Assert.That(getProps, Is.EquivalentTo(expectedGet16));
            Assert.That(getDoc.RootElement.GetProperty("location").GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(getProps.Any(p => p.Contains("ip", StringComparison.OrdinalIgnoreCase)), Is.False, "GET response must not leak IP address.");
        });

        var detail1 = await getResponse1.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail1, Is.Not.Null);

        var v1RowVersion = detail1!.RowVersion;
        Assert.That(v1RowVersion, Has.Length.EqualTo(8));

        // 2. PUT 10 fields snapshot
        var newPlantingDate = seeded.PlantingDate.AddDays(5);
        var putRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = newPlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Updated variety and planting date.",
            rowVersion = Convert.ToBase64String(v1RowVersion)
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var putContent = await putResponse.Content.ReadAsStringAsync();
        using var putDoc = JsonDocument.Parse(putContent);
        var putProps = putDoc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var expectedPut10 = new[]
        {
            "id", "plantPositionId", "varietyId", "plantingDate", "notes",
            "lifecycleStatus", "statusEffectiveDate", "statusReason", "replacesPlantId", "rowVersion"
        };
        Assert.Multiple(() =>
        {
            Assert.That(putProps, Is.EquivalentTo(expectedPut10));
            Assert.That(putDoc.RootElement.GetProperty("plantPositionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(putProps.Any(p => p.Contains("ip", StringComparison.OrdinalIgnoreCase)), Is.False, "PUT response must not leak IP address.");
        });

        var putDto = await putResponse.Content.ReadFromJsonAsync<PlantInformationResponse>(JsonOptions);
        Assert.That(putDto, Is.Not.Null);
        var putTokenBytes = Convert.FromBase64String(putDto!.RowVersion);
        Assert.Multiple(() =>
        {
            Assert.That(putDto.Id, Is.EqualTo(seeded.PlantId));
            Assert.That(putDto.PlantPositionId, Is.EqualTo(seeded.PositionId));
            Assert.That(putDto.PlantingDate, Is.EqualTo(newPlantingDate));
            Assert.That(putDto.Notes, Is.EqualTo("Updated variety and planting date."));
            Assert.That(putTokenBytes, Has.Length.EqualTo(8));
            Assert.That(putTokenBytes, Is.Not.EqualTo(v1RowVersion).AsCollection, "Committed PUT token must advance to a fresh 8-byte version.");
        });

        // 3. Next write with new committed rowVersion succeeds
        var nextWriteRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = newPlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Second follow-up note update.",
            rowVersion = putDto.RowVersion
        };

        var nextWriteResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", nextWriteRequest);
        Assert.That(nextWriteResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task UpdateInformation_NormalizedNoOp_ReturnsSuccessWithoutUpdateCommandOrAudit()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));

        int auditCountBefore;
        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            auditCountBefore = await preDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.PlantId);
        }

        var interceptor = new PlantInformationTestInterceptor();
        var clientWithInterceptor = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor);
            });
        }).CreateClient();
        clientWithInterceptor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var noOpRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = (string?)null,
            rowVersion = Convert.ToBase64String(detail.RowVersion)
        };

        var response = await clientWithInterceptor.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", noOpRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var putDto = await response.Content.ReadFromJsonAsync<PlantInformationResponse>(JsonOptions);
        Assert.That(putDto, Is.Not.Null);
        var putTokenBytes = Convert.FromBase64String(putDto!.RowVersion);
        Assert.Multiple(() =>
        {
            Assert.That(putTokenBytes, Has.Length.EqualTo(8));
            Assert.That(putTokenBytes, Is.EqualTo(detail.RowVersion).AsCollection, "Normalized no-op must preserve the exact same 8-byte RowVersion.");
        });

        // Verify no UPDATE command executed against Plants and no INSERT against ChangeHistories
        var updateCommand = interceptor.ExecutedCommands.FirstOrDefault(c =>
            c.Contains("Plants", StringComparison.OrdinalIgnoreCase) &&
            c.Contains("UPDATE", StringComparison.OrdinalIgnoreCase));
        Assert.That(updateCommand, Is.Null, "Normalized no-op must not execute UPDATE on Plants.");

        var auditInsertCommand = interceptor.ExecutedCommands.FirstOrDefault(c =>
            c.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
            c.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
        Assert.That(auditInsertCommand, Is.Null, "Normalized no-op must not execute INSERT on ChangeHistories.");

        using (var postScope = _factory.Services.CreateScope())
        {
            var postDb = postScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var auditCountAfter = await postDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.PlantId);
            Assert.That(auditCountAfter, Is.EqualTo(auditCountBefore), "Normalized no-op must not insert audit rows.");
        }
    }

    [Test]
    public async Task UpdateInformation_StaleRowVersion_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        const string staleRowVersion = "AQIDBAUGBwg=";
        var request = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Attempting update with stale row version",
            rowVersion = staleRowVersion
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
    }

    [Test]
    public async Task UpdateInformation_StaleNoOp_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));

        // Competing write commits first to the database, advancing DB RowVersion and updating notes
        const string v2Notes = "Intervening committed edit.";
        using (var compScope = _factory.Services.CreateScope())
        {
            var compDb = compScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await compDb.Plants.SingleAsync(p => p.Id == seeded.PlantId);
            plant.UpdateInformation(seeded.VarietyId, seeded.PlantingDate, v2Notes, PlantSpatialSeeder.VietnamToday());
            await compDb.SaveChangesAsync();
        }

        // Client sends the exact normalized CURRENT DB fields (matching DB variety, date, and v2Notes)
        // BUT with the stale client v1 rowVersion.
        // If version guard correctly precedes no-op detection, it returns 409 Conflict.
        // If version guard mistakenly ran after no-op detection, it would return 200 OK.
        var staleNoOpRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = v2Notes,
            rowVersion = Convert.ToBase64String(detail.RowVersion)
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", staleNoOpRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
    }

    [Test]
    public async Task UpdateInformation_SaveRace_UpdateVsUpdate_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));

        const string winnerNote = "Competing winner edit committed during race.";
        var interceptor = new PlantInformationTestInterceptor
        {
            OnBeforeUpdateAsync = async _ =>
            {
                using var competingScope = _factory.Services.CreateScope();
                var competingDb = competingScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var competingPlant = await competingDb.Plants.SingleAsync(p => p.Id == seeded.PlantId);
                var oldVariety = competingPlant.VarietyId;
                var oldDate = competingPlant.PlantingDate;
                var oldNotes = competingPlant.Notes;

                competingPlant.UpdateInformation(seeded.VarietyId, seeded.PlantingDate, winnerNote, PlantSpatialSeeder.VietnamToday());

                var history = CreateInformationUpdateAudit(
                    competingPlant, oldVariety, oldDate, oldNotes,
                    owner.UserId, DateTimeOffset.UtcNow);
                await competingDb.ChangeHistories.AddAsync(history);
                await competingDb.SaveChangesAsync();
            }
        };

        var clientWithInterceptor = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor);
            });
        }).CreateClient();
        clientWithInterceptor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var loserRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Loser request payload.",
            rowVersion = Convert.ToBase64String(detail.RowVersion)
        };

        var response = await clientWithInterceptor.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", loserRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));

        // Verify DB state: winner's changes persisted, loser's payload rejected
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var auditHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(freshPlant.Notes, Is.EqualTo(winnerNote));
            Assert.That(freshPlant.RowVersion, Has.Length.EqualTo(8));
            Assert.That(freshPlant.RowVersion, Is.Not.EqualTo(detail.RowVersion).AsCollection, "Winner's commit must advance rowVersion.");

            Assert.That(auditHistories.Any(h => h.Action == "Update" && h.NewValues != null && h.NewValues.Contains(winnerNote)), Is.True, "Winner audit record must exist.");
            Assert.That(auditHistories.Any(h => h.NewValues != null && h.NewValues.Contains("Loser request payload.")), Is.False, "Rejected loser must not emit audit history.");
        });
    }

    [Test]
    public async Task UpdateInformation_SaveRace_UpdateVsStatus_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        var interceptor = new PlantInformationTestInterceptor
        {
            OnBeforeUpdateAsync = async _ =>
            {
                using var competingScope = _factory.Services.CreateScope();
                var competingDb = competingScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var competingPlant = await competingDb.Plants.SingleAsync(p => p.Id == seeded.PlantId);
                var oldStatus = competingPlant.LifecycleStatus;
                var oldEffective = competingPlant.StatusEffectiveDate;

                competingPlant.EndPlant(PlantLifecycleStatus.Dead, PlantSpatialSeeder.VietnamToday(), "Tree died of pest.", PlantSpatialSeeder.VietnamToday());

                var statusHistory = CreateStatusChangeAudit(
                    competingPlant, oldStatus, oldEffective, owner.UserId, DateTimeOffset.UtcNow);
                await competingDb.ChangeHistories.AddAsync(statusHistory);
                await competingDb.SaveChangesAsync();
            }
        };

        var clientWithInterceptor = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor);
            });
        }).CreateClient();
        clientWithInterceptor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var updateRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Update attempted during concurrent status termination.",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var response = await clientWithInterceptor.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", updateRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var auditHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(freshPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(freshPlant.StatusReason, Is.EqualTo("Tree died of pest."));
            Assert.That(freshPlant.Notes ?? string.Empty, Does.Not.Contain("concurrent status termination"));
            Assert.That(freshPlant.RowVersion, Is.Not.EqualTo(detail!.RowVersion).AsCollection, "Status change must advance rowVersion.");

            Assert.That(auditHistories.Any(h => h.Action == "StatusChange" && h.NewValues != null && h.NewValues.Contains("Dead")), Is.True, "Winner status change audit must exist.");
            Assert.That(auditHistories.Any(h => h.NewValues != null && h.NewValues.Contains("concurrent status termination")), Is.False, "Rejected loser must not emit audit history.");
        });
    }

    [Test]
    public async Task UpdateInformation_SaveRace_UpdateVsReplacement_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        var interceptor = new PlantInformationTestInterceptor
        {
            OnBeforeUpdateAsync = async _ =>
            {
                using var competingScope = _factory.Services.CreateScope();
                var competingDb = competingScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var competingPlant = await competingDb.Plants.SingleAsync(p => p.Id == seeded.PlantId);
                var oldStatus = competingPlant.LifecycleStatus;
                var oldEffective = competingPlant.StatusEffectiveDate;

                var replaceResult = Plant.ReplacePlant(competingPlant, seeded.VarietyId, PlantSpatialSeeder.VietnamToday(), PlantSpatialSeeder.VietnamToday(), PlantLifecycleStatus.Removed, "Replacement occurred in race.");
                Assert.That(replaceResult.IsSuccess, Is.True);
                var (endedOldPlant, newPlant) = replaceResult.Value;

                await competingDb.Plants.AddAsync(newPlant);

                var oldStatusHistory = CreateStatusChangeAudit(
                    endedOldPlant!, oldStatus, oldEffective, owner.UserId, DateTimeOffset.UtcNow);
                var replacementHistory = CreateReplacementAudit(
                    newPlant, endedOldPlant?.StatusReason, owner.UserId, DateTimeOffset.UtcNow);

                await competingDb.ChangeHistories.AddRangeAsync(oldStatusHistory, replacementHistory);
                await competingDb.SaveChangesAsync();
            }
        };

        var clientWithInterceptor = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor);
            });
        }).CreateClient();
        clientWithInterceptor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var updateRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Update attempted during concurrent replacement.",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var response = await clientWithInterceptor.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", updateRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshOldPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var freshNewPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.ReplacesPlantId == seeded.PlantId);
        var oldAuditHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();
        var newAuditHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == freshNewPlant.Id)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            // Old plant state
            Assert.That(freshOldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(freshOldPlant.StatusReason, Is.EqualTo("Replacement occurred in race."));
            Assert.That(freshOldPlant.RowVersion, Is.Not.EqualTo(detail!.RowVersion).AsCollection, "Replacement must advance old plant rowVersion.");
            Assert.That(freshOldPlant.Notes ?? string.Empty, Does.Not.Contain("concurrent replacement"));

            // New plant state and link integrity
            Assert.That(freshNewPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(freshNewPlant.PlantPositionId, Is.EqualTo(freshOldPlant.PlantPositionId));
            Assert.That(freshNewPlant.ReplacesPlantId, Is.EqualTo(freshOldPlant.Id));
            Assert.That(freshNewPlant.RowVersion, Has.Length.EqualTo(8));

            // Audit assertions
            Assert.That(oldAuditHistories.Any(h => h.Action == "StatusChange" && h.NewValues != null && h.NewValues.Contains("Removed")), Is.True, "Winner status change audit for old plant must exist.");
            Assert.That(newAuditHistories.Any(h => h.Action == "Create" && h.NewValues != null && h.NewValues.Contains(freshOldPlant.Id.ToString())), Is.True, "Winner replacement audit for new plant must exist.");
            Assert.That(oldAuditHistories.Any(h => h.NewValues != null && h.NewValues.Contains("concurrent replacement")), Is.False, "Rejected loser must not emit audit history.");
        });
    }

    [Test]
    public async Task UpdateInformation_AtomicAuditRollback_WhenTransactionFails()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        Plant baselinePlant;
        int baselineAuditCount;
        using (var baseScope = _factory.Services.CreateScope())
        {
            var baseDb = baseScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            baselinePlant = await baseDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            baselineAuditCount = await baseDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.PlantId);
        }

        var interceptor = new PlantInformationTestInterceptor
        {
            SimulateAuditFailure = true
        };
        var txInterceptor = new PlantInformationTransactionInterceptor(interceptor);

        var clientWithInterceptor = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor);
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(txInterceptor);
            });
        }).CreateClient();
        clientWithInterceptor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var request = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = seeded.PlantingDate.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Atomic rollback test edit",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var response = await clientWithInterceptor.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        Assert.Multiple(() =>
        {
            Assert.That(interceptor.AtLeastOneWriteCompleted, Is.True, "At least one database modification write must have executed to completion in DB before failure.");
            Assert.That(interceptor.PlantUpdateCompleted || interceptor.AuditInsertCompleted, Is.True);
            Assert.That(interceptor.FaultTriggeredBeforeCommit, Is.True, "Fault must trigger before transaction commit.");
            Assert.That(txInterceptor.CommittingInvoked, Is.True, "Transaction committing seam must have been reached.");
            Assert.That(txInterceptor.RolledBackInvoked || txInterceptor.FailedInvoked, Is.True, "Transaction rollback/failure must have been invoked.");
            Assert.That(txInterceptor.ActiveTransaction, Is.Not.Null, "Seam must belong to an active transaction.");
        });

        // Verify with fresh scope: atomic rollback restores Plant state and creates no phantom audit rows
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var currentPlant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var currentAuditCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.PlantId);

        Assert.Multiple(() =>
        {
            Assert.That(currentPlant.PlantingDate, Is.EqualTo(baselinePlant.PlantingDate));
            Assert.That(currentPlant.VarietyId, Is.EqualTo(baselinePlant.VarietyId));
            Assert.That(currentPlant.Notes, Is.EqualTo(baselinePlant.Notes));
            Assert.That(currentPlant.StatusEffectiveDate, Is.EqualTo(baselinePlant.StatusEffectiveDate));
            Assert.That(currentPlant.RowVersion, Is.EqualTo(baselinePlant.RowVersion).AsCollection, "RowVersion must remain unchanged after rollback.");
            Assert.That(currentAuditCount, Is.EqualTo(baselineAuditCount), "Failure must roll back both Plant update and ChangeHistory insert atomically.");
        });
    }

    [Test]
    public async Task UpdateInformation_AuditClientIp_TrustedAndSpoofedHeaders_CapturesRemoteIpWithoutLeakage()
    {
        var controlledPeerIp = IPAddress.Parse("198.51.100.42");
        var clientWithPeerIp = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddTransient<IStartupFilter, ControlledPeerIpStartupFilter>();
            });
        }).CreateClient();

        var owner = await clientWithPeerIp.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        clientWithPeerIp.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var getResponse = await clientWithPeerIp.GetAsync($"/api/plants/{seeded.PlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);

        const string spoofedHeaderIp = "203.0.113.195";
        using var putRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/plants/{seeded.PlantId}")
        {
            Content = JsonContent.Create(new
            {
                varietyId = seeded.VarietyId,
                plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                notes = "Testing Client IP capture.",
                rowVersion = Convert.ToBase64String(detail!.RowVersion)
            })
        };
        putRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        putRequest.Headers.Add("X-Forwarded-For", spoofedHeaderIp);

        var putResponse = await clientWithPeerIp.SendAsync(putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var responseString = await putResponse.Content.ReadAsStringAsync();
        Assert.That(responseString, Does.Not.Contain(spoofedHeaderIp), "PUT response body must not leak Client IP.");
        Assert.That(responseString, Does.Not.Contain("clientIp"), "PUT response body must not contain clientIp property.");

        // Check GET response does not leak IP
        var getReload = await clientWithPeerIp.GetAsync($"/api/plants/{seeded.PlantId}");
        var getReloadString = await getReload.Content.ReadAsStringAsync();
        Assert.That(getReloadString, Does.Not.Contain(spoofedHeaderIp), "GET response body must not leak Client IP.");
        Assert.That(getReloadString, Does.Not.Contain("clientIp"), "GET response body must not contain clientIp property.");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId && h.Action == "Update")
            .OrderByDescending(h => h.ChangedAt)
            .ToListAsync();

        Assert.That(auditHistories, Has.Count.EqualTo(1), "Exactly 1 audit record must be emitted for the update.");
        var auditHistory = auditHistories[0];

        Assert.Multiple(() =>
        {
            Assert.That(auditHistory.ClientIp, Is.Not.Null);
            Assert.That(auditHistory.ClientIp, Is.Not.EqualTo(spoofedHeaderIp), "Untrusted X-Forwarded-For spoof header must not be captured as ClientIp.");
            Assert.That(auditHistory.ClientIp, Is.EqualTo(controlledPeerIp.ToString()), "Audit record must capture the exact controlled test-local peer IP.");
            Assert.That(auditHistory.ClientIp!.Length, Is.LessThanOrEqualTo(45));
            Assert.That(auditHistory.OldValues, Does.Not.Contain("clientIp"));
            Assert.That(auditHistory.NewValues, Does.Not.Contain("clientIp"));
            Assert.That(auditHistory.ChangedBy, Is.EqualTo(owner.UserId));
            Assert.That(auditHistory.ActorType, Is.EqualTo(ActorType.User));
        });
    }

    [Test]
    public async Task UpdateInformation_CrossFruitType_SuccessfullyUpdatesVariety()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        Guid newVarietyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var newFruitType = FruitType.Create("Cross Fruit");
            var newVariety = Variety.Create(newFruitType.Id, "Cross Variety");
            db.FruitTypes.Add(newFruitType);
            db.Varieties.Add(newVariety);
#if !NAME_KEY_DROP
            db.Entry(newFruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_CROSS_{Guid.NewGuid():N}"[..12]);
            db.Entry(newVariety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_CROSS_{Guid.NewGuid():N}"[..12]);
#endif
            await db.SaveChangesAsync();
            newVarietyId = newVariety.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);

        var putRequest = new
        {
            varietyId = newVarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Cross-FruitType correction.",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var putResult = await putResponse.Content.ReadFromJsonAsync<PlantInformationResponse>(JsonOptions);
        Assert.That(putResult!.VarietyId, Is.EqualTo(newVarietyId));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(plant.VarietyId, Is.EqualTo(newVarietyId));

            var history = await verifyDb.ChangeHistories.AsNoTracking()
                .Where(h => h.EntityId == seeded.PlantId && h.Action == "Update")
                .OrderByDescending(h => h.ChangedAt)
                .FirstOrDefaultAsync();
            Assert.That(history, Is.Not.Null);
            Assert.That(history!.ChangedFields, Does.Contain(nameof(Plant.VarietyId)));
        }
    }

    [Test]
    public async Task UpdateInformation_InactiveVariety_WhenUnchanged_SuccessfullyUpdatesNotesAndDate()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var variety = await db.Varieties.SingleAsync(v => v.Id == seeded.VarietyId);
            variety.Retire();
            await db.SaveChangesAsync();
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);

        var newDate = seeded.PlantingDate.AddDays(5);
        var putRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = newDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Kept inactive variety unchanged, updated notes.",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(plant.VarietyId, Is.EqualTo(seeded.VarietyId));
            Assert.That(plant.PlantingDate, Is.EqualTo(newDate));
            Assert.That(plant.Notes, Is.EqualTo("Kept inactive variety unchanged, updated notes."));
        }
    }

    [Test]
    public async Task UpdateInformation_InactiveVariety_WhenChanged_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        Guid retiredVarietyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var currentVariety = await db.Varieties.SingleAsync(v => v.Id == seeded.VarietyId);
            var retiredVariety = Variety.Create(currentVariety.FruitTypeId, "Retired Variety");
            retiredVariety.Retire();
            db.Varieties.Add(retiredVariety);
#if !NAME_KEY_DROP
            db.Entry(retiredVariety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_RET_{Guid.NewGuid():N}"[..12]);
#endif
            await db.SaveChangesAsync();
            retiredVarietyId = retiredVariety.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);

        var putRequest = new
        {
            varietyId = retiredVarietyId,
            plantingDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Attempting to change to inactive variety.",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var doc = JsonDocument.Parse(await putResponse.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Variety.Inactive"));
    }

    [Test]
    public async Task UpdateInformation_ReplacementPlant_WhenDateBeforePredecessorEffectiveDate_Returns400()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var today = PlantSpatialSeeder.VietnamToday();

        Guid replacementPlantId;
        Guid varietyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: false);
            varietyId = seeded.VarietyId;

            var oldPlant = await db.Plants.SingleAsync(p => p.Id == seeded.PlantId);
            oldPlant.EndPlant(PlantLifecycleStatus.Removed, today.AddDays(-10), "Old plant ended.", today);

            var repResult = Plant.Create(
                seeded.PositionId,
                seeded.VarietyId,
                today.AddDays(-5),
                today,
                "Replacement plant");
            Assert.That(repResult.IsSuccess, Is.True);
            var repPlant = repResult.Value;
            typeof(Plant).GetProperty(nameof(Plant.ReplacesPlantId))!.SetValue(repPlant, oldPlant.Id);

            db.Plants.Add(repPlant);
            await db.SaveChangesAsync();
            replacementPlantId = repPlant.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        var getResponse = await _client.GetAsync($"/api/plants/{replacementPlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);

        var putRequest = new
        {
            varietyId = varietyId,
            plantingDate = today.AddDays(-15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Attempting date before predecessor effective date.",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{replacementPlantId}", putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await putResponse.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate"));
    }

    [Test]
    public async Task UpdateInformation_LegacyPlant_WhenDateAfterStatusEffectiveDate_Returns400()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants.SingleAsync(p => p.Id == seeded.PlantId);
            typeof(Plant).GetProperty(nameof(Plant.PlantingDate))!.SetValue(plant, today.AddDays(-30));
            typeof(Plant).GetProperty(nameof(Plant.StatusEffectiveDate))!.SetValue(plant, today.AddDays(-20));
            await db.SaveChangesAsync();
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);

        var putRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = today.AddDays(-10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Attempting date after legacy status effective date.",
            rowVersion = Convert.ToBase64String(detail!.RowVersion)
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await putResponse.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.StatusEffectiveDateBeforePlantingDate"));
    }

    [Test]
    public async Task UpdateInformation_ActivePlant_SynchronizesStatusEffectiveDate_WhenEffectiveDateMatchedOldPlantingDate()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        var getResponse = await _client.GetAsync($"/api/plants/{seeded.PlantId}");
        var detail = await getResponse.Content.ReadFromJsonAsync<PlantDetailResponse>(JsonOptions);
        Assert.That(detail!.StatusEffectiveDate, Is.EqualTo(detail.PlantingDate));

        var newDate = today.AddDays(-12);
        var putRequest = new
        {
            varietyId = seeded.VarietyId,
            plantingDate = newDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            notes = "Synchronizing status effective date.",
            rowVersion = Convert.ToBase64String(detail.RowVersion)
        };

        var putResponse = await _client.PutAsJsonAsync($"/api/plants/{seeded.PlantId}", putRequest);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var putResult = await putResponse.Content.ReadFromJsonAsync<PlantInformationResponse>(JsonOptions);
        Assert.That(putResult!.PlantingDate, Is.EqualTo(newDate));
        Assert.That(putResult.StatusEffectiveDate, Is.EqualTo(newDate), "StatusEffectiveDate must be synchronized with new planting date.");

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await verifyDb.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(plant.PlantingDate, Is.EqualTo(newDate));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(newDate));
        }
    }

    [Test]
    public async Task UpdateInformation_WhenRowVersionBlank_Returns400Required()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var putRequest = new
        {
            varietyId = Guid.NewGuid(),
            plantingDate = "2026-01-01",
            notes = "Testing blank rowVersion",
            rowVersion = ""
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{Guid.NewGuid()}", putRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        Assert.That(doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Any(e => e.GetProperty("code").GetString() == "Plant.RowVersion.Required"), Is.True);
    }

    [Test]
    public async Task UpdateInformation_WhenRowVersionMalformed_Returns400InvalidFormat()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var putRequest = new
        {
            varietyId = Guid.NewGuid(),
            plantingDate = "2026-01-01",
            notes = "Testing malformed rowVersion",
            rowVersion = "not-a-valid-8-byte-base64"
        };

        var response = await _client.PutAsJsonAsync($"/api/plants/{Guid.NewGuid()}", putRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        Assert.That(doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Any(e => e.GetProperty("code").GetString() == "Plant.RowVersion.InvalidFormat"), Is.True);
    }

    private static ChangeHistory CreateInformationUpdateAudit(
        Plant plant,
        Guid oldVarietyId,
        DateOnly oldPlantingDate,
        string? oldNotes,
        Guid changedBy,
        DateTimeOffset changedAt,
        string clientIp = "127.0.0.1")
    {
        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();
        var fields = new List<string>();

        if (oldVarietyId != plant.VarietyId)
        {
            fields.Add(nameof(Plant.VarietyId));
            oldValues.Add("varietyId", oldVarietyId);
            newValues.Add("varietyId", plant.VarietyId);
        }
        if (oldPlantingDate != plant.PlantingDate)
        {
            fields.Add(nameof(Plant.PlantingDate));
            oldValues.Add("plantingDate", oldPlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            newValues.Add("plantingDate", plant.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        if (oldNotes != plant.Notes)
        {
            fields.Add(nameof(Plant.Notes));
            oldValues.Add("notes", oldNotes);
            newValues.Add("notes", plant.Notes);
        }

        return ChangeHistory.Create(
            entityType: nameof(Plant),
            entityId: plant.Id,
            action: "Update",
            changedFields: string.Join(",", fields),
            oldValues: JsonSerializer.Serialize(oldValues),
            newValues: JsonSerializer.Serialize(newValues),
            reason: null,
            changedBy: changedBy,
            actorType: ActorType.User,
            changedAt: changedAt,
            clientIp: clientIp);
    }

    private static ChangeHistory CreateStatusChangeAudit(
        Plant plant,
        PlantLifecycleStatus oldStatus,
        DateOnly oldEffectiveDate,
        Guid changedBy,
        DateTimeOffset changedAt)
    {
        var oldValues = JsonSerializer.Serialize(new
        {
            lifecycleStatus = oldStatus.ToString(),
            statusEffectiveDate = oldEffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });

        var newValues = JsonSerializer.Serialize(new
        {
            lifecycleStatus = plant.LifecycleStatus.ToString(),
            statusEffectiveDate = plant.StatusEffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });

        return ChangeHistory.Create(
            entityType: nameof(Plant),
            entityId: plant.Id,
            action: "StatusChange",
            changedFields: "LifecycleStatus,StatusEffectiveDate,StatusReason",
            oldValues: oldValues,
            newValues: newValues,
            reason: plant.StatusReason,
            changedBy: changedBy,
            actorType: ActorType.User,
            changedAt: changedAt);
    }

    private static ChangeHistory CreateReplacementAudit(
        Plant newPlant,
        string? reason,
        Guid changedBy,
        DateTimeOffset changedAt)
    {
        var newValues = JsonSerializer.Serialize(new
        {
            replacesPlantId = newPlant.ReplacesPlantId,
            varietyId = newPlant.VarietyId,
            plantingDate = newPlant.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });

        return ChangeHistory.Create(
            entityType: nameof(Plant),
            entityId: newPlant.Id,
            action: "Create",
            changedFields: "ReplacesPlantId,VarietyId,PlantingDate",
            oldValues: null,
            newValues: newValues,
            reason: reason,
            changedBy: changedBy,
            actorType: ActorType.User,
            changedAt: changedAt);
    }

    private sealed class ControlledPeerIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.42");
                    await nextMiddleware();
                });
                next(app);
            };
        }
    }
}
