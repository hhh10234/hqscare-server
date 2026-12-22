using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class InventoryItemsIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly List<HttpClient> _disposables = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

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

    private async Task<(HttpClient Client, Guid OrchardId, Guid OwnerId, string Token)> SetupOwnerAsync()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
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
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/orchards/{orchardId}/inventory-items/{created!.Id}"));

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{created.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));
        return detail;
    }

    private async Task SeedMovementAsync(Guid itemId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.InventoryItems.Include(i => i.Movements).SingleAsync(i => i.Id == itemId);
        var receipt = item.RecordStockReceipt(10m, 50000m, new DateTimeOffset(2026, 11, 6, 1, 0, 0, TimeSpan.Zero));
        Assert.That(receipt.IsSuccess, Is.True, "Test stock receipt must be valid.");
        await db.SaveChangesAsync();
    }

    private async Task SeedStockAsync(Guid itemId, Func<InventoryItem, Result> mutate)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.InventoryItems.Include(i => i.Movements).SingleAsync(i => i.Id == itemId);
        var result = mutate(item);
        Assert.That(result.IsSuccess, Is.True, "Test stock mutation must succeed.");
        await db.SaveChangesAsync();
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
        var detail = body.RootElement.GetProperty("detail").GetString();
        Assert.That(detail, Is.Not.Empty);
        return detail!;
    }

    private static async Task<IReadOnlyList<InventoryItemResponse>> GetListAsync(
        HttpClient client, Guid orchardId, string query)
    {
        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items?{query}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(list, Is.Not.Null);
        return list!.Items;
    }

    private static async Task ReceiveMaterialAsync(
        HttpClient client, Guid orchardId, InventoryItemResponse item, decimal packageQuantity)
    {
        var request = new RecordMaterialStockReceiptRequest(
            new DateTimeOffset(2026, 11, 8, 14, 30, 0, TimeSpan.FromHours(7)),
            packageQuantity,
            20000m,
            MovementSourceType.PrivatePurchase,
            null,
            item.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private static async Task PurchaseToolAsync(
        HttpClient client, Guid orchardId, InventoryItemResponse tool, int quantity)
    {
        var request = new RecordToolPurchaseRequest(
            new DateTimeOffset(2026, 11, 8, 14, 30, 0, TimeSpan.FromHours(7)),
            quantity,
            500000m,
            null,
            tool.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Create_LocalMaterial_Returns201AndDefaultsAndHistory()
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Local Material",
            unitId,
            null,
            null,
            null);

        var item = await CreateItemAsync(client, orchardId, request);

        Assert.Multiple(() =>
        {
            Assert.That(item.ConversionFactor, Is.EqualTo(1.0m));
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(item.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(item.StockUnitName, Does.StartWith("Unit "));
            Assert.That(item.InputProductId, Is.Null);
            Assert.That(item.InputProductName, Is.Null);
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == item.Id);
        Assert.Multiple(() =>
        {
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.EntityType, Is.EqualTo(nameof(InventoryItem)));
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task Create_MaterialMappedToActiveProduct_ReturnsMappingAndProductName()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var packageUnitId = await SeedUnitAsync();
        var productId = await CreateProductAsync(active: true);

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Mapped Material",
            unitId,
            productId,
            packageUnitId,
            50m);

        var item = await CreateItemAsync(client, orchardId, request);

        Assert.Multiple(() =>
        {
            Assert.That(item.InputProductId, Is.EqualTo(productId));
            Assert.That(item.InputProductName, Does.StartWith("Prod_"));
            Assert.That(item.PurchasePackage, Is.Null);
            Assert.That(item.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(item.ConversionFactor, Is.EqualTo(50m));
        });
    }

    [Test]
    public async Task Create_Tool_Returns201()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool,
            "Pruning Shears",
            unitId,
            null,
            null,
            null);

        var item = await CreateItemAsync(client, orchardId, request);

        Assert.Multiple(() =>
        {
            Assert.That(item.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
            Assert.That(item.ConversionFactor, Is.EqualTo(1.0m));
            Assert.That(item.InputProductId, Is.Null);
        });
    }

    [Test]
    public async Task Create_ToolWithProduct_Returns400InvalidItemType()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var productId = await CreateProductAsync(active: true);

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool,
            "Pruning Shears",
            unitId,
            productId,
            null,
            null);

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InventoryItem.InvalidItemType");
    }

    [Test]
    public async Task Create_WithInactiveProduct_Returns409InputProductInactive()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var inactiveProductId = await CreateProductAsync(active: false);

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Material Inactive Product",
            unitId,
            inactiveProductId,
            null,
            null);

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request);
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "InventoryItem.InputProductInactive");
    }

    [Test]
    public async Task Create_WithMissingProduct_Returns404()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var missingProductId = Guid.NewGuid();

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Material Missing Product",
            unitId,
            missingProductId,
            null,
            null);

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request);
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "InputProduct.NotFound");
    }

    [Test]
    public async Task Create_WithInactiveUnit_Returns409StockUnitInactive()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var inactiveUnitId = await SeedUnitAsync(active: false);

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Material Inactive Unit",
            inactiveUnitId,
            null,
            null,
            null);

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request);
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "InventoryItem.StockUnitInactive");
    }

    [Test]
    public async Task Create_WithMissingUnit_Returns404()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var missingUnitId = Guid.NewGuid();

        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Material Missing Unit",
            missingUnitId,
            null,
            null,
            null);

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request);
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Unit.NotFound");
    }

    [Test]
    public async Task Create_WhenProductAlreadyMappedEvenIfRetired_Returns409ProductAlreadyMapped()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var productId = await CreateProductAsync(active: true);

        var request1 = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Material 1",
            unitId,
            productId,
            null,
            null);
        var item1 = await CreateItemAsync(client, orchardId, request1);

        var statusReq = new UpdateInventoryItemStatusRequest(false, item1.RowVersion);
        using var statusResponse = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item1.Id}/status", statusReq);
        Assert.That(statusResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var request2 = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Material 2",
            unitId,
            productId,
            null,
            null);
        using var response2 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request2);
        await AssertProblemAsync(response2, HttpStatusCode.Conflict, "InventoryItem.ProductAlreadyMapped");
    }

    [Test]
    public async Task Create_SameProductInAnotherOrchard_Returns201()
    {
        var (client1, orchard1Id, _, _) = await SetupOwnerAsync();
        var (client2, orchard2Id, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var productId = await CreateProductAsync(active: true);

        var request1 = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Orchard 1 Item",
            unitId,
            productId,
            null,
            null);
        var item1 = await CreateItemAsync(client1, orchard1Id, request1);
        Assert.That(item1, Is.Not.Null);

        var request2 = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Orchard 2 Item",
            unitId,
            productId,
            null,
            null);
        var item2 = await CreateItemAsync(client2, orchard2Id, request2);
        Assert.That(item2, Is.Not.Null);
    }

    [Test]
    public async Task SaveChanges_WhenUniqueMappingIsViolated_ReturnsProductAlreadyMapped()
    {
        var (_, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var productId = await CreateProductAsync(active: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var created1 = InventoryItem.CreateConsumableMaterial(
                orchardId, "Concurrent Item 1", unitId, conversionFactor: 1.0m, inputProductId: productId);
            var created2 = InventoryItem.CreateConsumableMaterial(
                orchardId, "Concurrent Item 2", unitId, conversionFactor: 1.0m, inputProductId: productId);

            Assert.That(created1.IsSuccess, Is.True, "Test inventory item must be valid.");
            Assert.That(created2.IsSuccess, Is.True, "Test inventory item must be valid.");

            await db.InventoryItems.AddAsync(created1.Value);
            await db.InventoryItems.AddAsync(created2.Value);

            var result = await uow.SaveChangesAsync();
            Assert.Multiple(() =>
            {
                Assert.That(result.IsFailure, Is.True);
                Assert.That(result.Error.Code, Is.EqualTo("InventoryItem.ProductAlreadyMapped"));
            });
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var exists = await verifyDb.InventoryItems.AnyAsync(i => i.MemberOrchardId == orchardId);
            Assert.That(exists, Is.False);
        }
    }

    [Test]
    public async Task Update_WhenValid_ChangesFieldsAndRejectsStaleVersion()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unit1Id = await SeedUnitAsync();
        var unit2Id = await SeedUnitAsync();
        var packageUnit1Id = await SeedUnitAsync();
        var packageUnit2Id = await SeedUnitAsync();

        var created = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Initial Name",
            unit1Id,
            null,
            packageUnit1Id,
            10m));

        var updateReq = new UpdateInventoryItemRequest(
            "Updated Name",
            unit2Id,
            null,
            packageUnit2Id,
            20m,
            created.RowVersion);

        using var updateResponse = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{created.Id}", updateReq);
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{created.Id}");
        var updated = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(updated, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(updated!.ItemName, Is.EqualTo("Updated Name"));
            Assert.That(updated.StockUnitId, Is.EqualTo(unit2Id));
            Assert.That(updated.PurchasePackage, Is.Null);
            Assert.That(updated.PurchasePackageUnitId, Is.EqualTo(packageUnit2Id));
            Assert.That(updated.ConversionFactor, Is.EqualTo(20m));
            Assert.That(updated.RowVersion, Is.Not.EqualTo(created.RowVersion));
        });

        var staleReq = updateReq with { ItemName = "Stale Update" };
        using var staleResponse = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{created.Id}", staleReq);
        await AssertProblemAsync(staleResponse, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
    }

    [Test]
    public async Task Update_ChangeUnitAfterMovement_Returns409UnitCannotBeChanged()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unit1Id = await SeedUnitAsync();
        var unit2Id = await SeedUnitAsync();

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Material With Movement",
            unit1Id,
            null,
            null,
            null));

        await SeedMovementAsync(item.Id);

        using var get1 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var latest1 = await get1.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(latest1, Is.Not.Null);

        var changeUnitReq = new UpdateInventoryItemRequest(
            latest1!.ItemName,
            unit2Id,
            null,
            null,
            latest1.ConversionFactor,
            latest1.RowVersion);

        using var changeUnitResponse = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}", changeUnitReq);
        await AssertProblemAsync(changeUnitResponse, HttpStatusCode.Conflict, "InventoryItem.UnitCannotBeChanged");

        using var get2 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var latest2 = await get2.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(latest2, Is.Not.Null);

        var changeNameReq = new UpdateInventoryItemRequest(
            "New Name Same Unit",
            unit1Id,
            null,
            null,
            latest2!.ConversionFactor,
            latest2.RowVersion);

        using var changeNameResponse = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}", changeNameReq);
        Assert.That(changeNameResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Update_KeepMappingToProductThatBecameInactive_Returns200()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var productId = await CreateProductAsync(active: true);

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Item Mapped",
            unitId,
            productId,
            null,
            null));

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var getProd = await adminClient.GetAsync($"/api/input-products/{productId}");
        var prodDetail = await getProd.Content.ReadFromJsonAsync<InputProductResponse>(JsonOptions);
        using var statusResp = await adminClient.PutAsJsonAsync(
            $"/api/input-products/{productId}/status",
            new UpdateInputProductStatusRequest(false, prodDetail!.RowVersion));
        Assert.That(statusResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var getItem = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var freshItem = await getItem.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);

        var updateReq = new UpdateInventoryItemRequest(
            "Renamed Item Kept Inactive Product",
            unitId,
            productId,
            null,
            1m,
            freshItem!.RowVersion);

        using var updateResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}", updateReq);
        Assert.That(updateResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Update_ChangeMappingToInactiveProduct_Returns409InputProductInactive()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var inactiveProductId = await CreateProductAsync(active: false);

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Item Local",
            unitId,
            null,
            null,
            null));

        var updateReq = new UpdateInventoryItemRequest(
            "Try Map Inactive Product",
            unitId,
            inactiveProductId,
            null,
            1m,
            item.RowVersion);

        using var updateResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}", updateReq);
        await AssertProblemAsync(updateResp, HttpStatusCode.Conflict, "InventoryItem.InputProductInactive");
    }

    [Test]
    public async Task Status_RetireThenUpdateThenReactivate()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            "Lifecycle Item",
            unitId,
            null,
            null,
            null));

        // 1. Retire -> 200
        using var retireResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/status",
            new UpdateInventoryItemStatusRequest(false, item.RowVersion));
        Assert.That(retireResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var get1 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var detail1 = await get1.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail1!.Status, Is.EqualTo(InventoryItemStatus.Retired));

        // 2. PUT update on retired item -> 409 ItemRetired
        var updateReq = new UpdateInventoryItemRequest(
            "Try Update Retired", unitId, null, null, 1m, detail1.RowVersion);
        using var updateResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}", updateReq);
        await AssertProblemAsync(updateResp, HttpStatusCode.Conflict, "InventoryItem.ItemRetired");

        // 3. Retire again -> 409 AlreadyRetired
        using var retireAgainResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/status",
            new UpdateInventoryItemStatusRequest(false, detail1.RowVersion));
        await AssertProblemAsync(retireAgainResp, HttpStatusCode.Conflict, "InventoryItem.AlreadyRetired");

        // 4. Reactivate -> 200
        using var reactivateResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/status",
            new UpdateInventoryItemStatusRequest(true, detail1.RowVersion));
        Assert.That(reactivateResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var get2 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        var detail2 = await get2.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail2!.Status, Is.EqualTo(InventoryItemStatus.Active));

        // 5. Reactivate again -> 409 AlreadyActive
        using var reactivateAgainResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/status",
            new UpdateInventoryItemStatusRequest(true, detail2.RowVersion));
        await AssertProblemAsync(reactivateAgainResp, HttpStatusCode.Conflict, "InventoryItem.AlreadyActive");
    }

    [Test]
    public async Task List_FiltersByTypeStatusAndSearchWithPagination()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tag = $"Tag_{Guid.NewGuid():N}"[..8];

        var name1 = $"A_{tag}_mat1";
        var name2 = $"B_{tag}_mat2";
        var name3 = $"C_{tag}_tool";
        var name4 = $"D_other_{Guid.NewGuid():N}"[..20];

        var item1 = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, name1, unitId, null, null, null));
        var item2 = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, name2, unitId, null, null, null));
        var item3 = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool, name3, unitId, null, null, null));
        var item4 = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, name4, unitId, null, null, null));

        using var retireResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item2.Id}/status",
            new UpdateInventoryItemStatusRequest(false, item2.RowVersion));
        Assert.That(retireResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var route = $"/api/orchards/{orchardId}/inventory-items";

        // Without searchTerm -> 4 items
        using var allResp = await client.GetAsync(route);
        Assert.That(allResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var allList = await allResp.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(allList, Is.Not.Null);
        Assert.That(allList!.Metadata.TotalCount, Is.EqualTo(4));

        // Filter itemType=ReusableTool
        using var toolResp = await client.GetAsync($"{route}?itemType=ReusableTool&searchTerm={tag}");
        Assert.That(toolResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var toolList = await toolResp.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(toolList, Is.Not.Null);
        Assert.That(toolList!.Items, Has.Count.EqualTo(1));
        Assert.That(toolList.Items[0].Id, Is.EqualTo(item3.Id));

        // Filter status=Retired
        using var retiredResp = await client.GetAsync($"{route}?status=Retired&searchTerm={tag}");
        Assert.That(retiredResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var retiredList = await retiredResp.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(retiredList, Is.Not.Null);
        Assert.That(retiredList!.Items, Has.Count.EqualTo(1));
        Assert.That(retiredList.Items[0].Id, Is.EqualTo(item2.Id));

        // SearchTerm -> 3 items, ordered by ItemName
        using var searchResp = await client.GetAsync($"{route}?searchTerm={tag}");
        Assert.That(searchResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var searchList = await searchResp.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(searchList, Is.Not.Null);
        Assert.That(searchList!.Items, Has.Count.EqualTo(3));
        Assert.That(searchList.Metadata.TotalCount, Is.EqualTo(3));
        Assert.That(searchList.Items.Select(x => x.Id), Does.Not.Contain(item4.Id));
        var names = searchList.Items.Select(x => x.ItemName).ToArray();
        Assert.That(names, Is.EqualTo(names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray()));

        // Pagination: pageSize=2
        using var pageResp = await client.GetAsync($"{route}?searchTerm={tag}&pageSize=2&pageNumber=1");
        Assert.That(pageResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pagedList = await pageResp.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(pagedList, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(pagedList!.Items, Has.Count.EqualTo(2));
            Assert.That(pagedList.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(pagedList.Metadata.HasNextPage, Is.True);
        });
    }

    [Test]
    public async Task List_WhenSortByItemNameDescending_ReturnsNamesDescending()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var s = Guid.NewGuid().ToString("N")[..6];

        var a = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"A_{s}", unitId, null, null, null));
        var b = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"B_{s}", unitId, null, null, null));
        var c = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"C_{s}", unitId, null, null, null));

        var items = await GetListAsync(client, orchardId, "sortBy=ItemName&sortDirection=Desc");

        Assert.That(items.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { c.Id, b.Id, a.Id }));
    }

    [Test]
    public async Task List_WhenSortByItemTypeOrStatus_OrdersByFieldThenItemNameAscending()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var s = Guid.NewGuid().ToString("N")[..6];

        var bMat = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"B_{s}", unitId, null, null, null));
        var dMat = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"D_{s}", unitId, null, null, null));
        var aTool = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool, $"A_{s}", unitId, null, null, null));
        var cTool = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool, $"C_{s}", unitId, null, null, null));

        using var retireResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{dMat.Id}/status",
            new UpdateInventoryItemStatusRequest(false, dMat.RowVersion));
        Assert.That(retireResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var byTypeDesc = await GetListAsync(client, orchardId, "sortBy=ItemType&sortDirection=Desc");
        var byStatusAsc = await GetListAsync(client, orchardId, "sortBy=Status");
        var byStatusDesc = await GetListAsync(client, orchardId, "sortBy=Status&sortDirection=Desc");

        Assert.Multiple(() =>
        {
            Assert.That(byTypeDesc.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { aTool.Id, cTool.Id, bMat.Id, dMat.Id }));
            Assert.That(byStatusAsc.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { aTool.Id, bMat.Id, cTool.Id, dMat.Id }));
            Assert.That(byStatusDesc.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { dMat.Id, aTool.Id, bMat.Id, cTool.Id }));
        });
    }

    [Test]
    public async Task List_WhenSortByOnHandOrAvailableQuantity_OrdersByMatchingQuantity()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var s = Guid.NewGuid().ToString("N")[..6];

        var m1 = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"A_{s}", unitId, null, null, null));
        var m2 = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"B_{s}", unitId, null, null, null));
        var t1 = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool, $"C_{s}", unitId, null, null, null));

        await ReceiveMaterialAsync(client, orchardId, m1, 3m);
        await ReceiveMaterialAsync(client, orchardId, m2, 7m);
        await PurchaseToolAsync(client, orchardId, t1, 10);

        var byOnHand = await GetListAsync(client, orchardId, "sortBy=OnHandQuantity");
        var byAvailAsc = await GetListAsync(client, orchardId, "sortBy=AvailableQuantity");
        var byAvailDesc = await GetListAsync(client, orchardId, "sortBy=AvailableQuantity&sortDirection=Desc");

        var m1Item = byAvailAsc.Single(x => x.Id == m1.Id);
        var m2Item = byAvailAsc.Single(x => x.Id == m2.Id);
        var t1Item = byAvailAsc.Single(x => x.Id == t1.Id);

        Assert.Multiple(() =>
        {
            Assert.That(byOnHand.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { t1.Id, m1.Id, m2.Id }));
            Assert.That(byAvailAsc.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { m1.Id, m2.Id, t1.Id }));
            Assert.That(byAvailDesc.Select(x => x.Id).ToArray(), Is.EqualTo(new[] { t1.Id, m2.Id, m1.Id }));

            Assert.That(m1Item.OnHandQuantity, Is.EqualTo(3m));
            Assert.That(m2Item.OnHandQuantity, Is.EqualTo(7m));
            Assert.That(t1Item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(m1Item.AvailableQuantity, Is.EqualTo(3m));
            Assert.That(m2Item.AvailableQuantity, Is.EqualTo(7m));
            Assert.That(t1Item.AvailableQuantity, Is.EqualTo(10m));
        });
    }

    [Test]
    public async Task List_WhenSortedFieldHasTies_PagesWithoutOverlapInItemNameOrder()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var s = Guid.NewGuid().ToString("N")[..6];

        var c = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"C_{s}", unitId, null, null, null));
        var a = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"A_{s}", unitId, null, null, null));
        var b = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"B_{s}", unitId, null, null, null));

        var route = $"/api/orchards/{orchardId}/inventory-items?sortBy=OnHandQuantity&sortDirection=Desc&pageSize=2";

        using var page1Resp = await client.GetAsync($"{route}&pageNumber=1");
        Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page1 = await page1Resp.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(page1, Is.Not.Null);

        using var page2Resp = await client.GetAsync($"{route}&pageNumber=2");
        Assert.That(page2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page2 = await page2Resp.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(page2, Is.Not.Null);

        var combinedIds = page1!.Items.Concat(page2!.Items).Select(x => x.Id).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(page1.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(combinedIds, Is.Unique);
            Assert.That(combinedIds, Is.EqualTo(new[] { a.Id, b.Id, c.Id }));
        });
    }

    [TestCase("sortBy", "Foo")]
    [TestCase("sortDirection", "Up")]
    public async Task List_WhenSortValueNotInEnum_Returns400InvalidInputType(string parameter, string value)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();

        using var resp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items?{parameter}={value}");
        await AssertProblemAsync(resp, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var validationErrors = doc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(
            validationErrors.Any(e =>
                e.GetProperty("field").GetString() == parameter
                && e.GetProperty("code").GetString() == "Common.InvalidInputType"),
            Is.True);
    }

    [Test]
    public async Task OtherOwner_Gets404OnEveryEndpoint()
    {
        var (clientA, orchardAId, _, _) = await SetupOwnerAsync();
        var (clientB, orchardBId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        var itemA = await CreateItemAsync(clientA, orchardAId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Owner A Item", unitId, null, null, null));

        // 1. GET list on Orchard A via Client B
        using var getList = await clientB.GetAsync($"/api/orchards/{orchardAId}/inventory-items");
        await AssertProblemAsync(getList, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 2. GET detail on Orchard A via Client B
        using var getDetail = await clientB.GetAsync($"/api/orchards/{orchardAId}/inventory-items/{itemA.Id}");
        await AssertProblemAsync(getDetail, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 3. POST on Orchard A via Client B
        using var postResp = await clientB.PostAsJsonAsync($"/api/orchards/{orchardAId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, "B Item", unitId, null, null, null));
        await AssertProblemAsync(postResp, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 4. PUT on Orchard A via Client B
        using var putResp = await clientB.PutAsJsonAsync($"/api/orchards/{orchardAId}/inventory-items/{itemA.Id}",
            new UpdateInventoryItemRequest("Hacked", unitId, null, null, 1m, itemA.RowVersion));
        await AssertProblemAsync(putResp, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 5. PUT status on Orchard A via Client B
        using var statusResp = await clientB.PutAsJsonAsync($"/api/orchards/{orchardAId}/inventory-items/{itemA.Id}/status",
            new UpdateInventoryItemStatusRequest(false, itemA.RowVersion));
        await AssertProblemAsync(statusResp, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 6. GET item of A through Orchard of B -> 404 InventoryItem.NotFound
        using var getCross = await clientB.GetAsync($"/api/orchards/{orchardBId}/inventory-items/{itemA.Id}");
        await AssertProblemAsync(getCross, HttpStatusCode.NotFound, "InventoryItem.NotFound");

        // Verify A's item is unchanged
        using var getA = await clientA.GetAsync($"/api/orchards/{orchardAId}/inventory-items/{itemA.Id}");
        var freshA = await getA.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(freshA!.ItemName, Is.EqualTo("Owner A Item"));
        Assert.That(freshA.Status, Is.EqualTo(InventoryItemStatus.Active));
    }

    [Test]
    public async Task CooperativeRepresentative_Gets403()
    {
        var (_, orchardId, _, _) = await SetupOwnerAsync();
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var response = await adminClient.GetAsync($"/api/orchards/{orchardId}/inventory-items");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Anonymous_Gets401()
    {
        var (_, orchardId, _, _) = await SetupOwnerAsync();
        using var anonClient = _factory.CreateClient();

        using var getResp = await anonClient.GetAsync($"/api/orchards/{orchardId}/inventory-items");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        using var postResp = await anonClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, "Anon Item", Guid.NewGuid(), null, null, null));
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task InvalidInput_ReturnsStableFieldCodes()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        // Missing itemType and empty name
        using var resp1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new { itemName = "", stockUnitId = unitId });
        await AssertProblemAsync(resp1, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        using var doc1 = JsonDocument.Parse(await resp1.Content.ReadAsStringAsync());
        var codes = doc1.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        Assert.That(codes, Does.Contain("InventoryItem.ItemType.Required"));
        Assert.That(codes, Does.Contain("InventoryItem.ItemName.Required"));

        // Invalid itemType string
        using var resp2 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new { itemType = "Machine", itemName = "Valid Name", stockUnitId = unitId });
        await AssertProblemAsync(resp2, HttpStatusCode.BadRequest, "Common.ValidationFailed");
    }

    [TestCase("create")]
    [TestCase("update")]
    [TestCase("status")]
    public async Task Writes_WhenHistoryFails_RollBackEntity(string action)
    {
        var (client, orchardId, _, token) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var original = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Rollback Item", unitId, null, null, null));

        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidHistoryRepository>())));
        using var testClient = factory.CreateClient();
        testClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var newName = $"New_Item_{Guid.NewGuid():N}";
        using var response = action switch
        {
            "create" => await testClient.PostAsJsonAsync(
                $"/api/orchards/{orchardId}/inventory-items",
                new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, newName, unitId, null, null, null)),
            "update" => await testClient.PutAsJsonAsync(
                $"/api/orchards/{orchardId}/inventory-items/{original.Id}",
                new UpdateInventoryItemRequest("Updated But Failed", unitId, null, null, 1m, original.RowVersion)),
            "status" => await testClient.PutAsJsonAsync(
                $"/api/orchards/{orchardId}/inventory-items/{original.Id}/status",
                new UpdateInventoryItemStatusRequest(false, original.RowVersion)),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        // Verify original item unchanged
        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{original.Id}");
        var unchanged = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(unchanged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(unchanged!.ItemName, Is.EqualTo("Rollback Item"));
            Assert.That(unchanged.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(unchanged.RowVersion, Is.EqualTo(original.RowVersion));
        });

        // Verify no newly created item in DB
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.InventoryItems.AnyAsync(i => i.MemberOrchardId == orchardId && i.ItemName == newName), Is.False);
    }

    [Test]
    public async Task Get_MaterialWithStockAndReservation_ReturnsOnHandMinusReservedAsAvailable()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var itemName = $"Avail_{Guid.NewGuid():N}"[..20];
        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            itemName,
            unitId,
            null,
            null,
            null);
        var item = await CreateItemAsync(client, orchardId, request);

        await SeedStockAsync(item.Id, i =>
        {
            var r = i.RecordStockReceipt(10m, 50000m, new DateTimeOffset(2026, 11, 6, 1, 0, 0, TimeSpan.Zero));
            return r.IsFailure ? r : i.ReserveMaterial(3m);
        });

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        using var listResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items?searchTerm={Uri.EscapeDataString(itemName)}");
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list = await listResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(list, Is.Not.Null);
        Assert.That(list!.Items, Has.Count.EqualTo(1));
        var listItem = list.Items[0];

        Assert.Multiple(() =>
        {
            Assert.That(detail!.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(detail.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(detail.AvailableQuantity, Is.EqualTo(7m));

            Assert.That(listItem.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(listItem.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(listItem.AvailableQuantity, Is.EqualTo(7m));
        });
    }

    [Test]
    public async Task Get_MaterialReservedAboveOnHand_ReturnsNegativeAvailable()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var itemName = $"Avail_{Guid.NewGuid():N}"[..20];
        var request = new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial,
            itemName,
            unitId,
            null,
            null,
            null);
        var item = await CreateItemAsync(client, orchardId, request);

        await SeedStockAsync(item.Id, i =>
        {
            var r = i.RecordStockReceipt(2m, 50000m, new DateTimeOffset(2026, 11, 6, 1, 0, 0, TimeSpan.Zero));
            return r.IsFailure ? r : i.ReserveMaterial(5m);
        });

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        using var listResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items?searchTerm={Uri.EscapeDataString(itemName)}");
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list = await listResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(list, Is.Not.Null);
        Assert.That(list!.Items, Has.Count.EqualTo(1));
        var listItem = list.Items[0];

        Assert.Multiple(() =>
        {
            Assert.That(detail!.OnHandQuantity, Is.EqualTo(2m));
            Assert.That(detail.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(detail.AvailableQuantity, Is.EqualTo(-3m));

            Assert.That(listItem.OnHandQuantity, Is.EqualTo(2m));
            Assert.That(listItem.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(listItem.AvailableQuantity, Is.EqualTo(-3m));
        });
    }

    [Test]
    public async Task Get_Tool_KeepsToolAvailablePool()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var itemName = $"Avail_{Guid.NewGuid():N}"[..20];
        var request = new CreateInventoryItemRequest(
            InventoryItemType.ReusableTool,
            itemName,
            unitId,
            null,
            null,
            null);
        var item = await CreateItemAsync(client, orchardId, request);

        await SeedStockAsync(item.Id, i => i.RecordToolPurchase(4, 1000m, new DateTimeOffset(2026, 11, 6, 1, 0, 0, TimeSpan.Zero)));

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        using var listResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items?searchTerm={Uri.EscapeDataString(itemName)}");
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list = await listResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(list, Is.Not.Null);
        Assert.That(list!.Items, Has.Count.EqualTo(1));
        var listItem = list.Items[0];

        Assert.Multiple(() =>
        {
            Assert.That(detail!.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(detail.AvailableQuantity, Is.EqualTo(4m));

            Assert.That(listItem.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(listItem.AvailableQuantity, Is.EqualTo(4m));
        });
    }

    private sealed class InvalidHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalid = ChangeHistory.Create(
                history.EntityType,
                history.EntityId,
                history.Action,
                history.ChangedFields,
                history.OldValues,
                history.NewValues,
                history.Reason,
                Guid.NewGuid(),
                history.ActorType,
                history.ChangedAt);
            await context.ChangeHistories.AddAsync(invalid, ct);
        }

        public async Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            foreach (var history in histories)
            {
                await AddAsync(history, ct);
            }
        }
    }
}
