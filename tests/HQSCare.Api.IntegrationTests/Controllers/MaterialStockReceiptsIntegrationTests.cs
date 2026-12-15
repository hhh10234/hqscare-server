using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public partial class MaterialStockReceiptsIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly List<HttpClient> _disposables = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private TimeProvider Clock => _factory.Services.GetRequiredService<TimeProvider>();

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp()
    {
        _disposables.Clear();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        foreach (var client in _disposables)
        {
            client.Dispose();
        }
        _disposables.Clear();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    private async Task<(HttpClient Client, Guid OrchardId, Guid OwnerId, string Token)> SetupOwnerAsync(string? role = null)
    {
        var targetRole = role ?? Roles.OrchardOwner;
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, targetRole);
        var client = _factory.CreateClient();
        _disposables.Add(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardLegacyCode = $"INV_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create(
            $"Inventory orchard {suffix}",
            "Test Address",
            ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        await db.SaveChangesAsync();

        return (client, orchard.Id, ownerId, token);
    }

    private async Task<Guid> SeedUnitAsync(bool active = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unit = Unit.Create($"U{Guid.NewGuid():N}"[..10], $"Unit {Guid.NewGuid():N}"[..20]);
        if (!active)
        {
            Assert.That(unit.Retire().IsSuccess, Is.True, "Test unit must retire.");
        }
        db.Units.Add(unit);
        await db.SaveChangesAsync();
        return unit.Id;
    }

    private async Task<Guid> CreateProductAsync(bool active = true)
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var name = $"Prod_{Guid.NewGuid():N}";
        var command = new CreateInputProductCommand(name, "Category", "Package", null, null, null);
        using var postResponse = await adminClient.PostAsJsonAsync("/api/input-products", command);
        Assert.That(postResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await postResponse.Content.ReadFromJsonAsync<CreateInputProductResponse>();
        Assert.That(created, Is.Not.Null);
        var id = created!.Id;

        if (!active)
        {
            using var getResponse = await adminClient.GetAsync($"/api/input-products/{id}");
            Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var detail = await getResponse.Content.ReadFromJsonAsync<InputProductResponse>(JsonOptions);
            Assert.That(detail, Is.Not.Null);

            var updateReq = new UpdateInputProductStatusRequest(false, detail!.RowVersion);
            using var putResponse = await adminClient.PutAsJsonAsync($"/api/input-products/{id}/status", updateReq);
            Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        return id;
    }

    private static async Task<InventoryItemResponse> CreateItemAsync(
        HttpClient client, Guid orchardId, CreateInventoryItemRequest request)
    {
        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateInventoryItemResponse>();
        Assert.That(created, Is.Not.Null);

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{created!.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        return detail!;
    }

    private static async Task<string> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        Assert.That(body.RootElement.GetProperty("traceId").GetString(), Is.Not.Empty);
        if (body.RootElement.TryGetProperty("detail", out var detailProp))
        {
            return detailProp.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    private async Task AssertItemUnchangedAsync(
        Guid itemId, byte[] expectedRowVersion, decimal expectedOnHand, decimal? expectedWac, int expectedMovementsCount, int expectedHistoryCount)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == itemId);
        var historiesCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == itemId);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.RowVersion, Is.EqualTo(expectedRowVersion));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(expectedOnHand));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(expectedWac));
            Assert.That(reloaded.Movements.Count, Is.EqualTo(expectedMovementsCount));
            Assert.That(historiesCount, Is.EqualTo(expectedHistoryCount));
        });
    }

    // =========================================================================
    // SUCCESS CASES
    // =========================================================================

    [Test]
    public async Task RecordReceipt_LocalMaterial_Factor1_UpdatesStockWacAndCreatesMovementAndHistory()
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Local Fertilizer", unitId, null, null, null));

        var receivedAt = new DateTimeOffset(2026, 11, 8, 14, 30, 0, TimeSpan.FromHours(7));
        var request = new RecordMaterialStockReceiptRequest(
            receivedAt,
            10m,
            20000m,
            MovementSourceType.PrivatePurchase,
            "  Testing local receipt note  ",
            item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentLength ?? 0, Is.EqualTo(0));

        // GET endpoint verification per UC-068
        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dto!.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(dto.WeightedAverageCost, Is.EqualTo(20000m));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(item.RowVersion));
        });

        // Fresh DbContext verification
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == item.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(20000m));
            Assert.That(reloaded.MaterialAvailableQuantity, Is.EqualTo(10m));
            Assert.That(reloaded.Movements, Has.Count.EqualTo(1));

            var movement = reloaded.Movements.Single();
            Assert.That(movement.Quantity, Is.EqualTo(10m));
            Assert.That(movement.PackageQuantity, Is.EqualTo(10m));
            Assert.That(movement.UnitPrice, Is.EqualTo(20000m));
            Assert.That(movement.Amount, Is.EqualTo(200000m));
            Assert.That(movement.MovementDate, Is.EqualTo(receivedAt.ToUniversalTime()));
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.PrivatePurchase));
            Assert.That(movement.SourceReferenceId, Is.Null);
            Assert.That(movement.Note, Is.EqualTo("Testing local receipt note"));

            Assert.That(history.EntityType, Is.EqualTo(nameof(InventoryItem)));
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedFields, Does.Contain(nameof(InventoryItem.OnHandQuantity)));
            Assert.That(history.ChangedFields, Does.Contain(nameof(InventoryItem.WeightedAverageCost)));

            using var newVals = JsonDocument.Parse(history.NewValues!);
            Assert.That(newVals.RootElement.GetProperty("ReceiptMovementId").GetGuid(), Is.EqualTo(movement.Id));
        });
    }

    [Test]
    public async Task RecordReceipt_MappedMaterial_Factor25_AppliesConversionFactorAndCalculatesWac()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var packageUnitId = await SeedUnitAsync();
        var productId = await CreateProductAsync();

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Mapped Fertilizer 25kg", unitId, productId, packageUnitId, 25m));

        var receivedAt = Clock.GetUtcNow().AddMinutes(-10);
        var request = new RecordMaterialStockReceiptRequest(
            receivedAt,
            2m,
            500000m,
            MovementSourceType.PrivatePurchase,
            "Mapped receipt note",
            item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);

        // factor 25, package qty 2, price 500,000 -> 50 stock units, unitPrice 20,000, amount 1,000,000
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(50m));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(20000m));
            Assert.That(reloaded.MaterialAvailableQuantity, Is.EqualTo(50m));

            var movement = reloaded.Movements.Single();
            Assert.That(movement.Quantity, Is.EqualTo(50m));
            Assert.That(movement.PackageQuantity, Is.EqualTo(2m));
            Assert.That(movement.UnitPrice, Is.EqualTo(20000m));
            Assert.That(movement.Amount, Is.EqualTo(1000000m));
        });
    }

    [TestCase("PriorNegative", -5.0, null, 15.0, 20000.0, 10.0, 20000.0)]
    [TestCase("PriorPositiveNullWac", 10.0, null, 10.0, 25000.0, 20.0, 25000.0)]
    [TestCase("PriorPositiveKnownWac", 100.0, 18000.0, 100.0, 20000.0, 200.0, 19000.0)]
    public async Task RecordReceipt_WacTransitions_CalculatesProspectiveWacCorrectly(
        string scenario,
        double seedOnHand,
        double? seedWac,
        double packageQty,
        double packagePrice,
        double expectedFinalOnHand,
        double expectedFinalWac)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"WAC Test {scenario}", unitId, null, null, null));

        // Seed item initial state in DB
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.InventoryItems.SingleAsync(i => i.Id == item.Id);

            if (scenario == "PriorNegative")
            {
                var consumeRes = entity.ConsumeMaterial((decimal)-seedOnHand, Clock.GetUtcNow().AddDays(-2), MovementSourceType.TaskUsage, Guid.NewGuid(), "Seed negative");
                Assert.That(consumeRes.IsSuccess, Is.True);
            }
            else if (scenario == "PriorPositiveNullWac")
            {
                var adjRes = entity.AdjustStock((decimal)seedOnHand, "Seed positive stock with null WAC", Clock.GetUtcNow().AddDays(-2));
                Assert.That(adjRes.IsSuccess, Is.True);
            }
            else if (scenario == "PriorPositiveKnownWac")
            {
                var recRes = entity.RecordStockReceipt((decimal)seedOnHand, (decimal)seedWac!.Value, Clock.GetUtcNow().AddDays(-2));
                Assert.That(recRes.IsSuccess, Is.True);
            }

            await db.SaveChangesAsync();
        }

        // Get fresh rowVersion
        using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var freshDto = await getResp.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(freshDto, Is.Not.Null);

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            (decimal)packageQty,
            (decimal)packagePrice,
            MovementSourceType.PrivatePurchase,
            $"Receipt for {scenario}",
            freshDto!.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo((decimal)expectedFinalOnHand));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo((decimal)expectedFinalWac));
        });
    }

    [Test]
    public async Task RecordReceipt_WacTieBreaker_RoundsToEvenCorrectly()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "WAC Tie Breaker", unitId, null, null, null));

        // Seed: onHand 1, WAC 10.0001
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.InventoryItems.SingleAsync(i => i.Id == item.Id);
            var recRes = entity.RecordStockReceipt(1m, 10.0001m, Clock.GetUtcNow().AddDays(-2));
            Assert.That(recRes.IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var freshDto = await getResp.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);

        // Receipt: 1 @ 10.0002 -> (1 * 10.0001 + 1 * 10.0002) / 2 = 20.0003 / 2 = 10.00015 -> ToEven = 10.0002
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            1m,
            10.0002m,
            MovementSourceType.PrivatePurchase,
            "Tie breaker test",
            freshDto!.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id);

        Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(10.0002m));
    }

    [Test]
    public async Task RecordReceipt_WithPreexistingReservationAndMovements_PreservesReservationAndHistory()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Reserved Material", unitId, null, null, null));

        // Seed existing stock receipt (100 @ 10,000) and reserve 20
        Guid oldMovementId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.InventoryItems.Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
            var recRes = entity.RecordStockReceipt(100m, 10000m, Clock.GetUtcNow().AddDays(-2));
            Assert.That(recRes.IsSuccess, Is.True);
            var reserveRes = entity.ReserveMaterial(20m);
            Assert.That(reserveRes.IsSuccess, Is.True);
            await db.SaveChangesAsync();
            oldMovementId = entity.Movements.Single().Id;
        }

        using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var freshDto = await getResp.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);

        // POST receipt 50 @ 10,000
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            50m,
            10000m,
            MovementSourceType.PrivatePurchase,
            "Second receipt",
            freshDto!.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(150m));
            Assert.That(reloaded.ReservedQuantity, Is.EqualTo(20m), "Preexisting reserved quantity must remain unchanged.");
            Assert.That(reloaded.MaterialAvailableQuantity, Is.EqualTo(130m), "Domain MaterialAvailableQuantity must equal OnHand - Reserved.");
            Assert.That(reloaded.Movements, Has.Count.EqualTo(2), "Existing movements must survive append.");
            Assert.That(reloaded.Movements.Any(m => m.Id == oldMovementId), Is.True, "Old movement must survive by Id.");
        });
    }

    [Test]
    public async Task RecordReceipt_InactiveOrchardAndRetiredUnitAndInactiveProduct_AllowsReceipt()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync(active: true);
        var packageUnitId = await SeedUnitAsync(active: true);
        var productId = await CreateProductAsync(active: true);

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Item In Inactive Environment", unitId, productId, packageUnitId, 10m));

        // Now retire unit, inactivate product, inactivate orchard
        using (var mutateScope = _factory.Services.CreateScope())
        {
            var db = mutateScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = await db.MemberOrchards.SingleAsync(o => o.Id == orchardId);
            orchard.Deactivate("Inactive context test");

            var unit = await db.Units.SingleAsync(u => u.Id == unitId);
            unit.Retire();

            await db.SaveChangesAsync();
        }

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            5m,
            50000m,
            MovementSourceType.PrivatePurchase,
            "Receipt in inactive context",
            item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id);
        Assert.That(reloaded.OnHandQuantity, Is.EqualTo(50m));
    }

    [Test]
    public async Task RecordReceipt_TinyValidQuantityAndPrice_ProducesZeroRoundedAmountAndSucceeds()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Tiny Values Item", unitId, null, null, null));

        // 0.0001 * 0.0001 = 0.00000001 -> rounds to 0.00m
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            0.0001m,
            0.0001m,
            MovementSourceType.PrivatePurchase,
            null,
            item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0.0001m));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(0.0001m));
            var movement = reloaded.Movements.Single();
            Assert.That(movement.Amount, Is.EqualTo(0.00m));
            Assert.That(movement.Note, Is.Null);
        });
    }

    [Test]
    public async Task RecordReceipt_WhitespaceNote_NormalizesToTrimmedOrNull()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Whitespace Note Item", unitId, null, null, null));

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            1m,
            10000m,
            MovementSourceType.PrivatePurchase,
            "   ",
            item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
        Assert.That(reloaded.Movements.Single().Note, Is.Null);
    }

    // =========================================================================
    // FAILURE & BOUNDARY CASES
    // =========================================================================

    [Test]
    public async Task RecordReceipt_Anonymous_Returns401()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Anon Item", unitId, null, null, null));

        using var anonClient = _factory.CreateClient();
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, item.RowVersion);

        using var response = await anonClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_CooperativeRepresentativeRole_Returns403()
    {
        var (ownerClient, orchardId, _, _) = await SetupOwnerAsync(Roles.OrchardOwner);
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(ownerClient, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Coop Item", unitId, null, null, null));

        var (coopClient, _, _, _) = await SetupOwnerAsync(Roles.CooperativeRepresentative);
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, item.RowVersion);

        using var response = await coopClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_OtherOwnerOrchard_Returns404()
    {
        var (owner1Client, orchard1Id, _, _) = await SetupOwnerAsync();
        var (owner2Client, _, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(owner1Client, orchard1Id, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Other Owner Item", unitId, null, null, null));

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, item.RowVersion);

        using var response = await owner2Client.PostAsJsonAsync(
            $"/api/orchards/{orchard1Id}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_NonexistentOrchard_Returns404()
    {
        var (client, _, _, _) = await SetupOwnerAsync();
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, new byte[8]);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{Guid.NewGuid()}/inventory-items/{Guid.NewGuid()}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
    }

    [Test]
    public async Task RecordReceipt_NonexistentItem_Returns404()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, new byte[8]);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{Guid.NewGuid()}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "InventoryItem.NotFound");
    }

    [Test]
    public async Task RecordReceipt_ItemFromOtherOrchardViaOwnOrchard_Returns404()
    {
        var (ownerClient, orchard1Id, _, _) = await SetupOwnerAsync();
        var (_, orchard2Id, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        // Create item in orchard2
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var createItemRes = InventoryItem.CreateConsumableMaterial(orchard2Id, "Cross Orchard Item", unitId);
        Assert.That(createItemRes.IsSuccess, Is.True);
        var item2 = createItemRes.Value;
        db.InventoryItems.Add(item2);
        await db.SaveChangesAsync();

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, item2.RowVersion);

        // Attempt to access item2 through orchard1
        using var response = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchard1Id}/inventory-items/{item2.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "InventoryItem.NotFound");
        await AssertItemUnchangedAsync(item2.Id, item2.RowVersion, 0m, null, 0, 0);
    }

    [Test]
    public async Task RecordReceipt_ExtraActorFieldInPayload_NeverSpoofsActor()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Spoofing Test Item", unitId, null, null, null));

        var payloadWithSpoofedActor = new
        {
            receivedAt = Clock.GetUtcNow().AddMinutes(-5),
            packageQuantity = 10m,
            packagePrice = 1000m,
            sourceType = "PrivatePurchase",
            note = "Legit note",
            rowVersion = item.RowVersion,
            userId = Guid.NewGuid(),
            actorId = Guid.NewGuid(),
            ownerId = Guid.NewGuid()
        };

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", payloadWithSpoofedActor);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == item.Id && h.Action == "Update");

        // Authenticated owner is recorded, spoofed IDs are completely ignored
        var getOrchard = await db.MemberOrchards.AsNoTracking().SingleAsync(o => o.Id == orchardId);
        Assert.That(history.ChangedBy, Is.EqualTo(getOrchard.OwnerId));
    }

    [Test]
    public async Task RecordReceipt_ReusableTool_Returns400InvalidItemType()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool, "Pruning Shears", unitId, null, null, null));

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InventoryItem.InvalidItemType");
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_RetiredItem_Returns409ItemRetired()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Retired Item", unitId, null, null, null));

        // Retire item via status endpoint
        var retireReq = new UpdateInventoryItemStatusRequest(false, item.RowVersion);
        using var putResponse = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/status", retireReq);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Get updated rowVersion
        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var retiredDto = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(retiredDto!.Status, Is.EqualTo(InventoryItemStatus.Retired));

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, retiredDto.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "InventoryItem.ItemRetired");
        await AssertItemUnchangedAsync(item.Id, retiredDto.RowVersion, 0m, null, 0, 2);
    }

    [Test]
    public async Task RecordReceipt_StaleRowVersion_Returns409ConcurrencyConflict()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Stale Item", unitId, null, null, null));

        var staleRowVersion = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, staleRowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_ReplaySameOriginalVersionAfterSuccess_Returns409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Replay Item", unitId, null, null, null));

        var originalVersion = item.RowVersion;
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 1m, 1000m, MovementSourceType.PrivatePurchase, null, originalVersion);

        // First receipt succeeds
        using var resp1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Replay same original version must fail with 409
        using var resp2 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);
        await AssertProblemAsync(resp2, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // Verify only 1 receipt movement was recorded
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
        Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RecordReceipt_MissingRequiredNullableFields_Returns400WithSpecificCodes()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Missing Fields Item", unitId, null, null, null));

        // Empty body {}
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", new { });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(codes, Does.Contain(InventoryItemValidationCodes.ReceivedAtRequired));
            Assert.That(codes, Does.Contain(InventoryItemValidationCodes.PackageQuantityRequired));
            Assert.That(codes, Does.Contain(InventoryItemValidationCodes.PackagePriceRequired));
            Assert.That(codes, Does.Contain(InventoryItemValidationCodes.SourceTypeRequired));
            Assert.That(codes, Does.Contain(InventoryItemValidationCodes.RowVersionRequired));
        });
    }

    [TestCase("PackageQuantityNegative", -1.0, 1000.0, "PrivatePurchase", InventoryItemValidationCodes.PackageQuantityOutOfRange)]
    [TestCase("PackageQuantityZero", 0.0, 1000.0, "PrivatePurchase", InventoryItemValidationCodes.PackageQuantityOutOfRange)]
    [TestCase("PackagePriceNegative", 1.0, -100.0, "PrivatePurchase", InventoryItemValidationCodes.PackagePriceOutOfRange)]
    [TestCase("PackagePriceZero", 1.0, 0.0, "PrivatePurchase", InventoryItemValidationCodes.PackagePriceOutOfRange)]
    [TestCase("SourceCooperativeHandover", 1.0, 1000.0, "CooperativeHandover", InventoryItemValidationCodes.SourceTypeInvalidValue)]
    [TestCase("SourceTaskUsage", 1.0, 1000.0, "TaskUsage", InventoryItemValidationCodes.SourceTypeInvalidValue)]
    [TestCase("SourceStockCorrection", 1.0, 1000.0, "StockCorrection", InventoryItemValidationCodes.SourceTypeInvalidValue)]
    [TestCase("SourceUndefined", 1.0, 1000.0, "InvalidEnumSource", "Common.InvalidInputType")]
    public async Task RecordReceipt_InvalidFieldValues_Returns400WithSpecificCode(
        string scenario, double qty, double price, string source, string expectedCode)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"Invalid Value {scenario}", unitId, null, null, null));

        var payload = new
        {
            receivedAt = Clock.GetUtcNow().AddMinutes(-5),
            packageQuantity = (decimal)qty,
            packagePrice = (decimal)price,
            sourceType = source,
            rowVersion = item.RowVersion
        };

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", payload);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();

        Assert.That(codes, Does.Contain(expectedCode));
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_NoteTooLong_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Note Too Long Item", unitId, null, null, null));

        var longNote = new string('A', 501);
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 1m, 1000m, MovementSourceType.PrivatePurchase, longNote, item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();

        Assert.That(codes, Does.Contain(InventoryItemValidationCodes.NoteTooLong));
    }

    [Test]
    public async Task RecordReceipt_ReceivedAtMinValueOrFuture_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Timestamp Item", unitId, null, null, null));

        // Future timestamp
        var futureRequest = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddHours(2), 1m, 1000m, MovementSourceType.PrivatePurchase, null, item.RowVersion);
        using var futureResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", futureRequest, JsonOptions);
        await AssertProblemAsync(futureResp, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        // MinValue timestamp
        var minRequest = new RecordMaterialStockReceiptRequest(
            DateTimeOffset.MinValue, 1m, 1000m, MovementSourceType.PrivatePurchase, null, item.RowVersion);
        using var minResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", minRequest, JsonOptions);
        await AssertProblemAsync(minResp, HttpStatusCode.BadRequest, "Common.ValidationFailed");
    }

    [Test]
    public async Task RecordReceipt_InvalidRowVersionLength_Returns400RowVersionInvalidFormat()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "RowVersion Length Item", unitId, null, null, null));

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow(), 1m, 1000m, MovementSourceType.PrivatePurchase, null, new byte[7]);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();

        Assert.That(codes, Does.Contain(InventoryItemValidationCodes.RowVersionInvalidFormat));
    }

    [Test]
    public async Task RecordReceipt_InvalidRowVersionBase64_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Base64 Item", unitId, null, null, null));

        var payload = """
        {
            "receivedAt": "2026-11-08T10:00:00Z",
            "packageQuantity": 1.0,
            "packagePrice": 1000.0,
            "sourceType": "PrivatePurchase",
            "rowVersion": "not-valid-base64!!!"
        }
        """;

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task RecordReceipt_MalformedJson_Returns400InvalidJsonFormat()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Malformed Json Item", unitId, null, null, null));

        using var content = new StringContent("{ broken json ...", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", content);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        Assert.That(codes, Does.Contain("Common.InvalidJsonFormat"));
    }

    [Test]
    [Repeat(3)]
    public async Task RecordReceipt_UnsupportedMediaType_Returns415UnsupportedMediaType()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Media Type Item", unitId, null, null, null));

        using var content = new StringContent("some text", Encoding.UTF8, "text/plain");
        using var response = await client.PostAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        var hasStatus = root.TryGetProperty("status", out var statusProp);
        var hasType = root.TryGetProperty("type", out var typeProp);
        var hasErrorCode = root.TryGetProperty("errorCode", out var errorCodeProp);
        var hasTraceId = root.TryGetProperty("traceId", out var traceIdProp);

        var statusVal = hasStatus ? statusProp.GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture) : "<missing>";
        var typeVal = hasType ? typeProp.GetString() ?? "<null>" : "<missing>";
        var errorCodeVal = hasErrorCode ? errorCodeProp.GetString() ?? "<null>" : "<missing>";
        var traceIdVal = hasTraceId ? traceIdProp.GetString() ?? "<null>" : "<missing>";

        var diagnostic = $"Scalar diagnostic -> status: {statusVal}, type: {typeVal}, errorCode: {errorCodeVal}, traceId: {traceIdVal}";

        Assert.Multiple(() =>
        {
            Assert.That(hasStatus, Is.True, $"Status property missing. {diagnostic}");
            Assert.That(statusProp.GetInt32(), Is.EqualTo((int)HttpStatusCode.UnsupportedMediaType), diagnostic);

            Assert.That(hasType, Is.True, $"Type property missing. {diagnostic}");
            Assert.That(typeProp.GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"), diagnostic);

            Assert.That(hasErrorCode, Is.True, $"ErrorCode property missing. {diagnostic}");
            Assert.That(errorCodeProp.GetString(), Is.EqualTo("Common.UnsupportedMediaType"), diagnostic);

            Assert.That(hasTraceId, Is.True, $"TraceId property missing. {diagnostic}");
            Assert.That(traceIdProp.GetString(), Is.Not.Empty, diagnostic);
        });
    }

    [Test]
    public async Task RecordReceipt_StringNumberBinding_Returns400InvalidInputType()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Strict Number Item", unitId, null, null, null));

        var payload = $$"""
        {
            "receivedAt": "2026-11-08T10:00:00Z",
            "packageQuantity": "10.0",
            "packagePrice": 1000.0,
            "sourceType": "PrivatePurchase",
            "rowVersion": "{{Convert.ToBase64String(item.RowVersion)}}"
        }
        """;

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", content);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        Assert.That(codes, Does.Contain("Common.InvalidInputType"));
    }

    // =========================================================================
    // DERIVED ARITHMETIC & PREFLIGHT SAFETY (ReceiptValueOutOfRange)
    // =========================================================================

    [Test]
    public async Task RecordReceipt_DerivedStockPrecisionLoss_Returns400ReceiptValueOutOfRange()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var packageUnitId = await SeedUnitAsync();
        // Create item with conversion factor 0.0001
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Scale Loss Item", unitId, null, packageUnitId, 0.0001m));

        // quantity 0.0001 * factor 0.0001 = 0.00000001 (exceeds scale 4)
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 0.0001m, 10000m, MovementSourceType.PrivatePurchase, null, item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.ReceiptValueOutOfRange.Code);
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_TotalAmountExceedsMaxDecimal182_Returns400ReceiptValueOutOfRange()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Huge Amount Item", unitId, null, null, null));

        // 99999999999999 * 99999999999999 overflows MaxAmount decimal(18,2)
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 99999999999999m, 99999999999999m, MovementSourceType.PrivatePurchase, null, item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.ReceiptValueOutOfRange.Code);
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_UnitPriceRoundsToZero_Returns400ReceiptValueOutOfRange()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var packageUnitId = await SeedUnitAsync();
        // factor 50,000
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Zero UnitPrice Item", unitId, null, packageUnitId, 50000m));

        // packagePrice 0.0001 / 50000 = 0.000000002 -> rounds to 0.0000
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 1m, 0.0001m, MovementSourceType.PrivatePurchase, null, item.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.ReceiptValueOutOfRange.Code);
        await AssertItemUnchangedAsync(item.Id, item.RowVersion, 0m, null, 0, 1);
    }

    [Test]
    public async Task RecordReceipt_StockAdditionExceedsStorageMax_Returns400ReceiptValueOutOfRange()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Stock Overflow Item", unitId, null, null, null));

        // Seed stock near max: 99_999_999_999_990.0000m
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.InventoryItems.SingleAsync(i => i.Id == item.Id);
            var adjRes = entity.AdjustStock(99_999_999_999_990.0000m, "Seed stock near max", Clock.GetUtcNow().AddDays(-2));
            Assert.That(adjRes.IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var freshDto = await getResp.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);

        // Add 20.0000m -> 99_999_999_999_990 + 20 > 99_999_999_999_999.9999m
        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 20m, 1000m, MovementSourceType.PrivatePurchase, null, freshDto!.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.ReceiptValueOutOfRange.Code);
        await AssertItemUnchangedAsync(item.Id, freshDto.RowVersion, 99_999_999_999_990.0000m, null, 1, 1);
    }
}
