using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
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
public sealed class InventoryPackageSizeIntegrationTests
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
        var orchard = MemberOrchard.Create(
            $"Package orchard {suffix}",
            "Test Address",
            ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"PKG_{suffix}".ToUpperInvariant());
        await db.SaveChangesAsync();

        return (client, orchard.Id, ownerId, token);
    }

    private async Task<(Guid Id, string Name)> SeedUnitAsync(string namePrefix, bool active = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unit = Unit.Create($"P{Guid.NewGuid():N}"[..10], $"{namePrefix} {Guid.NewGuid():N}"[..30]);
        if (!active)
        {
            Assert.That(unit.Retire().IsSuccess, Is.True, "Test unit must retire.");
        }
        db.Units.Add(unit);
        await db.SaveChangesAsync();
        return (unit.Id, unit.Name);
    }

    private static async Task<InventoryItemResponse> CreateItemAsync(
        HttpClient client, Guid orchardId, CreateInventoryItemRequest request)
    {
        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateInventoryItemResponse>();
        Assert.That(created, Is.Not.Null);

        return await GetItemAsync(client, orchardId, created!.Id);
    }

    private static async Task<InventoryItemResponse> GetItemAsync(HttpClient client, Guid orchardId, Guid itemId)
    {
        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{itemId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        return detail!;
    }

    private static Task<HttpResponseMessage> PostReceiptAsync(
        HttpClient client, Guid orchardId, Guid itemId, RecordMaterialStockReceiptRequest request)
        => client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{itemId}/receipts", request, JsonOptions);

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

    private static async Task AssertValidationCodeAsync(HttpResponseMessage response, string code)
    {
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString())
            .ToArray();
        Assert.That(codes, Does.Contain(code));
    }

    private async Task<int> CountMovementsAsync(Guid itemId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.InventoryMovements.AsNoTracking().CountAsync(m => m.InventoryItemId == itemId);
    }

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}"[..(prefix.Length + 9)];

    [Test]
    public async Task IT_FE05B_01_CreateWithPackageUnit_ReturnsStructuredPackage()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag50Id, bag50Name) = await SeedUnitAsync("bag50");

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("Fertilizer"), kgId, null, bag50Id, 50m));

        Assert.Multiple(() =>
        {
            Assert.That(item.PurchasePackageUnitId, Is.EqualTo(bag50Id));
            Assert.That(item.PurchasePackageUnitName, Is.EqualTo(bag50Name));
            Assert.That(item.ConversionFactor, Is.EqualTo(50m));
            Assert.That(item.ConversionFactorLocked, Is.False);
            Assert.That(item.PurchasePackage, Is.Null);
        });
    }

    [Test]
    public async Task IT_FE05B_02_CreateFactorWithoutPackageUnit_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var itemName = UniqueName("NoPkgUnit");

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, itemName, kgId, null, null, 50m));

        await AssertValidationCodeAsync(response, InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await db.InventoryItems.AsNoTracking()
            .AnyAsync(i => i.MemberOrchardId == orchardId && i.ItemName == itemName);
        Assert.That(exists, Is.False);
    }

    [Test]
    public async Task IT_FE05B_03_CreatePackageUnitEqualsStockUnit_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, UniqueName("SameUnit"), kgId, null, kgId, 50m));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.InvalidPackageSize.Code);
    }

    [Test]
    public async Task IT_FE05B_04_CreateMissingPackageUnit_Returns404()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, UniqueName("MissingPkgUnit"), kgId, null, Guid.NewGuid(), 50m));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, UnitErrors.NotFoundCode);
    }

    [Test]
    public async Task IT_FE05B_04_CreateInactivePackageUnit_Returns409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (inactiveBag50Id, _) = await SeedUnitAsync("bag50", active: false);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, UniqueName("InactivePkgUnit"), kgId, null, inactiveBag50Id, 50m));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, InventoryItemErrors.PackageUnitInactive.Code);
    }

    [Test]
    public async Task IT_FE05B_05_ReceiptWithoutPackageFields_UsesItemDefault()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("DefaultReceipt"), kgId, null, bag25Id, 25m));

        var receivedAt = Clock.GetUtcNow().AddMinutes(-10);
        using var response = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            receivedAt, 2m, 500_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(50m));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(20_000m));
            Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
            var movement = reloaded.Movements.Single();
            Assert.That(movement.Quantity, Is.EqualTo(50m));
            Assert.That(movement.UnitPrice, Is.EqualTo(20_000m));
            Assert.That(movement.Amount, Is.EqualTo(1_000_000m));
            Assert.That(movement.QuantityPerPackage, Is.EqualTo(25m));
            Assert.That(movement.PackageUnitId, Is.EqualTo(bag25Id));
        });
    }

    [Test]
    public async Task IT_FE05B_06_ReceiptWithOtherPackageSize_ConvertsToStockUnit()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var (bag50Id, bag50Name) = await SeedUnitAsync("bag50");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("OtherSizeReceipt"), kgId, null, bag25Id, 25m));

        var receivedAt = Clock.GetUtcNow().AddMinutes(-10);
        using var response = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            receivedAt, 2m, 600_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion, bag50Id, 50m));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(100m));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(12_000m));
        });

        using var movementsResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}/movements");
        Assert.That(movementsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await movementsResp.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.That(paged!.Items, Has.Count.EqualTo(1));

        var movementDto = paged.Items.Single();
        var updatedItem = await GetItemAsync(client, orchardId, item.Id);

        Assert.Multiple(() =>
        {
            Assert.That(movementDto.PackageUnitId, Is.EqualTo(bag50Id));
            Assert.That(movementDto.PackageUnitName, Is.EqualTo(bag50Name));
            Assert.That(movementDto.QuantityPerPackage, Is.EqualTo(50m));
            Assert.That(movementDto.Quantity, Is.EqualTo(100m));
            Assert.That(movementDto.UnitPrice, Is.EqualTo(12_000m));
            Assert.That(updatedItem.ConversionFactor, Is.EqualTo(25m));
            Assert.That(updatedItem.PurchasePackageUnitId, Is.EqualTo(bag25Id));
        });
    }

    [Test]
    public async Task IT_FE05B_07_TwoReceiptsWithDifferentSizes_KeepOwnSizeAndAverageWac()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var (bag50Id, _) = await SeedUnitAsync("bag50");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("TwoSizes"), kgId, null, bag25Id, 25m));

        var firstAt = Clock.GetUtcNow().AddMinutes(-20);
        using var resp1 = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            firstAt, 2m, 500_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion));
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var fresh = await GetItemAsync(client, orchardId, item.Id);
        var secondAt = Clock.GetUtcNow().AddMinutes(-10);
        using var resp2 = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            secondAt, 1m, 600_000m, MovementSourceType.PrivatePurchase, null, fresh.RowVersion, bag50Id, 50m));
        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var movementsResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}/movements");
        Assert.That(movementsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await movementsResp.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.That(paged!.Items, Has.Count.EqualTo(2));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id);

        Assert.Multiple(() =>
        {
            Assert.That(paged.Items[0].PackageUnitId, Is.EqualTo(bag25Id));
            Assert.That(paged.Items[0].QuantityPerPackage, Is.EqualTo(25m));
            Assert.That(paged.Items[1].PackageUnitId, Is.EqualTo(bag50Id));
            Assert.That(paged.Items[1].QuantityPerPackage, Is.EqualTo(50m));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(16_000m));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(100m));
        });
    }

    [Test]
    public async Task IT_FE05B_08_ReceiptOnlyPackageUnit_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var (bag50Id, _) = await SeedUnitAsync("bag50");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("OnlyPkgUnit"), kgId, null, bag25Id, 25m));

        using var response = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 500_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion, bag50Id, null));

        await AssertValidationCodeAsync(response, InventoryItemValidationCodes.QuantityPerPackageRequired);
        Assert.That(await CountMovementsAsync(item.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_FE05B_08_ReceiptOnlyQuantityPerPackage_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("OnlyQtyPerPkg"), kgId, null, bag25Id, 25m));

        using var response = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 500_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion, null, 50m));

        await AssertValidationCodeAsync(response, InventoryItemValidationCodes.PackageUnitIdRequired);
        Assert.That(await CountMovementsAsync(item.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_FE05B_09_ReceiptInactivePackageUnit_Returns409WithoutMovement()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var (inactiveBag50Id, _) = await SeedUnitAsync("bag50", active: false);
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("ReceiptInactiveUnit"), kgId, null, bag25Id, 25m));

        using var response = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 500_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion, inactiveBag50Id, 50m));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, InventoryItemErrors.PackageUnitInactive.Code);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id);
        var movementCount = await CountMovementsAsync(item.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(movementCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_FE05B_09_ReceiptMissingPackageUnit_Returns404WithoutMovement()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("ReceiptMissingUnit"), kgId, null, bag25Id, 25m));

        using var response = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 500_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion, Guid.NewGuid(), 50m));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, UnitErrors.NotFoundCode);
        Assert.That(await CountMovementsAsync(item.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_FE05B_10_ConversionFactorLocksAfterFirstReceipt()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("FactorLock"), kgId, null, bag25Id, 25m));

        using var updateBeforeResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}",
            new UpdateInventoryItemRequest(item.ItemName, kgId, null, bag25Id, 30m, item.RowVersion));
        Assert.That(updateBeforeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var afterUpdate = await GetItemAsync(client, orchardId, item.Id);
        Assert.That(afterUpdate.ConversionFactorLocked, Is.False);

        using var receiptResp = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 300_000m, MovementSourceType.PrivatePurchase, null, afterUpdate.RowVersion));
        Assert.That(receiptResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var afterReceipt = await GetItemAsync(client, orchardId, item.Id);
        Assert.That(afterReceipt.ConversionFactorLocked, Is.True);

        using var updateAfterResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}",
            new UpdateInventoryItemRequest(item.ItemName, kgId, null, bag25Id, 40m, afterReceipt.RowVersion));
        await AssertProblemAsync(updateAfterResp, HttpStatusCode.Conflict, InventoryItemErrors.ConversionFactorLocked.Code);

        var finalItem = await GetItemAsync(client, orchardId, item.Id);
        Assert.That(finalItem.ConversionFactor, Is.EqualTo(30m));
    }

    [Test]
    public async Task IT_FE05B_11_AfterLock_ChangingOnlyPackageUnitSucceeds()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var (bag50Id, _) = await SeedUnitAsync("bag50");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("ChangePkgUnitAfterLock"), kgId, null, bag25Id, 25m));

        using var receiptResp = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 500_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion));
        Assert.That(receiptResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var afterReceipt = await GetItemAsync(client, orchardId, item.Id);
        using var putResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}",
            new UpdateInventoryItemRequest(item.ItemName, kgId, null, bag50Id, 25m, afterReceipt.RowVersion));
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var updatedItem = await GetItemAsync(client, orchardId, item.Id);
        using var movementsResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}/movements");
        Assert.That(movementsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await movementsResp.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.That(paged!.Items, Has.Count.EqualTo(1));

        Assert.Multiple(() =>
        {
            Assert.That(updatedItem.PurchasePackageUnitId, Is.EqualTo(bag50Id));
            Assert.That(updatedItem.ConversionFactor, Is.EqualTo(25m));
            Assert.That(paged.Items[0].PackageUnitId, Is.EqualTo(bag25Id));
            Assert.That(paged.Items[0].QuantityPerPackage, Is.EqualTo(25m));
        });
    }

    [Test]
    public async Task IT_FE05B_12_CooperativeHandoverReceiptAlsoLocksFactor()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("CoopHandoverLock"), kgId, null, bag25Id, 25m));

        // Seed the cooperative handover receipt directly via the domain entity because setting up the full FE-01 handover flow is out of scope here.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.InventoryItems.Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
            var res = entity.RecordStockReceipt(1m, 300_000m, Clock.GetUtcNow().AddMinutes(-10), MovementSourceType.CooperativeHandover);
            Assert.That(res.IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        var fresh = await GetItemAsync(client, orchardId, item.Id);
        using var putResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}",
            new UpdateInventoryItemRequest(item.ItemName, kgId, null, bag25Id, 30m, fresh.RowVersion));

        await AssertProblemAsync(putResp, HttpStatusCode.Conflict, InventoryItemErrors.ConversionFactorLocked.Code);
    }

    [Test]
    public async Task IT_FE05B_13_LegacyFreeTextPackage_StillReadableAndClearedOnUpdate()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("LegacyPkg"), kgId, null, bag25Id, 25m));

        using var firstReceipt = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-20), 1m, 250_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion));
        Assert.That(firstReceipt.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [InventoryItems] SET [PurchasePackage] = N'Bao 25kg', [PurchasePackageUnitId] = NULL WHERE [Id] = {item.Id}");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [InventoryMovements] SET [QuantityPerPackage] = NULL, [PackageUnitId] = NULL WHERE [InventoryItemId] = {item.Id}");
        }

        var legacyItem = await GetItemAsync(client, orchardId, item.Id);
        Assert.Multiple(() =>
        {
            Assert.That(legacyItem.PurchasePackage, Is.EqualTo("Bao 25kg"));
            Assert.That(legacyItem.PurchasePackageUnitId, Is.Null);
            Assert.That(legacyItem.ConversionFactorLocked, Is.True);
        });

        using var secondReceipt = await PostReceiptAsync(client, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 250_000m, MovementSourceType.PrivatePurchase, null, legacyItem.RowVersion));
        Assert.That(secondReceipt.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
            var latestMovement = reloaded.Movements.OrderBy(m => m.MovementDate).Last();
            Assert.Multiple(() =>
            {
                Assert.That(reloaded.OnHandQuantity, Is.EqualTo(50m));
                Assert.That(latestMovement.QuantityPerPackage, Is.EqualTo(25m));
                Assert.That(latestMovement.PackageUnitId, Is.Null);
            });
        }

        var beforePut = await GetItemAsync(client, orchardId, item.Id);
        using var putResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}",
            new UpdateInventoryItemRequest(item.ItemName, kgId, null, bag25Id, 25m, beforePut.RowVersion));
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var afterPut = await GetItemAsync(client, orchardId, item.Id);
        Assert.Multiple(() =>
        {
            Assert.That(afterPut.PurchasePackage, Is.Null);
            Assert.That(afterPut.PurchasePackageUnitId, Is.EqualTo(bag25Id));
        });
    }

    [Test]
    public async Task IT_FE05B_14_CreateDuplicateActiveName_Returns409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"Ure bao {suffix}", kgId, null, null, 1m));

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, $"  URE   bao {suffix}  ", kgId, null, null, 1m));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, InventoryItemErrors.DuplicateName.Code);
    }

    [Test]
    public async Task IT_FE05B_14_CreateNameOfRetiredItem_Succeeds()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var itemName = UniqueName("RetiredName");

        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, itemName, kgId, null, null, 1m));

        using var retireResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/status",
            new UpdateInventoryItemStatusRequest(false, item.RowVersion));
        Assert.That(retireResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var createResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, itemName, kgId, null, null, 1m));
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task IT_FE05B_15_RenameToDuplicate_Returns409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var nameA = UniqueName("ItemA");
        var nameB = UniqueName("ItemB");

        await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, nameA, kgId, null, null, 1m));
        var itemB = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, nameB, kgId, null, null, 1m));

        using var putResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{itemB.Id}",
            new UpdateInventoryItemRequest(nameA, kgId, null, null, 1m, itemB.RowVersion));

        await AssertProblemAsync(putResp, HttpStatusCode.Conflict, InventoryItemErrors.DuplicateName.Code);

        var reloadedB = await GetItemAsync(client, orchardId, itemB.Id);
        Assert.That(reloadedB.ItemName, Is.EqualTo(nameB));
    }

    [Test]
    public async Task IT_FE05B_15_ReactivateWhenNameTaken_Returns409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var itemName = UniqueName("ReactivateDup");

        var itemA = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, itemName, kgId, null, null, 1m));

        using var retireResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{itemA.Id}/status",
            new UpdateInventoryItemStatusRequest(false, itemA.RowVersion));
        Assert.That(retireResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, itemName, kgId, null, null, 1m));

        var retiredA = await GetItemAsync(client, orchardId, itemA.Id);
        using var reactivateResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{itemA.Id}/status",
            new UpdateInventoryItemStatusRequest(true, retiredA.RowVersion));

        await AssertProblemAsync(reactivateResp, HttpStatusCode.Conflict, InventoryItemErrors.DuplicateName.Code);

        var finalA = await GetItemAsync(client, orchardId, itemA.Id);
        Assert.That(finalA.Status, Is.EqualTo(InventoryItemStatus.Retired));
    }

    [Test]
    public async Task IT_FE05B_16_LocalMaterialEndpoint_PackageUnitAndDuplicateName()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag50Id, _) = await SeedUnitAsync("bag50");
        var (inactiveBag50Id, _) = await SeedUnitAsync("bag50", active: false);
        var materialName = UniqueName("LocalMat");

        using var createResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/materials",
            new CreateLocalMaterialRequest(materialName, kgId, 50m, bag50Id));
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdDto = await createResp.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.That(createdDto, Is.Not.Null);
        Assert.That(createdDto!.PurchasePackageUnitId, Is.EqualTo(bag50Id));

        using var dupResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/materials",
            new CreateLocalMaterialRequest(materialName, kgId, 50m, bag50Id));
        await AssertProblemAsync(dupResp, HttpStatusCode.Conflict, InventoryItemErrors.DuplicateName.Code);

        using var inactiveResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/materials",
            new CreateLocalMaterialRequest(UniqueName("LocalMatInactive"), kgId, 50m, inactiveBag50Id));
        await AssertProblemAsync(inactiveResp, HttpStatusCode.Conflict, InventoryItemErrors.PackageUnitInactive.Code);
    }

    [Test]
    public async Task IT_FE05B_16_LocalToolEndpoint_DuplicateName_Returns409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, $"Keo {suffix}", kgId, null, null, 1m));

        using var toolResp = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/tools",
            new CreateLocalToolRequest($"keo {suffix}", kgId));

        await AssertProblemAsync(toolResp, HttpStatusCode.Conflict, InventoryItemErrors.DuplicateName.Code);
    }

    [Test]
    public async Task IT_FE05B_17_OtherOwner_Returns404OnCreateUpdateReceipt()
    {
        var (ownerAClient, orchardAId, _, _) = await SetupOwnerAsync();
        var (ownerBClient, _, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag25Id, _) = await SeedUnitAsync("bag25");
        var (bag50Id, _) = await SeedUnitAsync("bag50");

        var itemA = await CreateItemAsync(ownerAClient, orchardAId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("OwnerAItem"), kgId, null, bag25Id, 25m));

        using var createResp = await ownerBClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items",
            new CreateInventoryItemRequest(InventoryItemType.ConsumableMaterial, UniqueName("OwnerBAttempt"), kgId, null, bag50Id, 50m));
        await AssertProblemAsync(createResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        using var updateResp = await ownerBClient.PutAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{itemA.Id}",
            new UpdateInventoryItemRequest(UniqueName("OwnerBHijack"), kgId, null, bag50Id, 50m, itemA.RowVersion));
        await AssertProblemAsync(updateResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        using var receiptResp = await PostReceiptAsync(ownerBClient, orchardAId, itemA.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 600_000m, MovementSourceType.PrivatePurchase, null, itemA.RowVersion, bag50Id, 50m));
        await AssertProblemAsync(receiptResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == itemA.Id);
        var movementCount = await CountMovementsAsync(itemA.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(movementCount, Is.EqualTo(0));
            Assert.That(reloaded.PurchasePackageUnitId, Is.EqualTo(bag25Id));
        });
    }

    [Test]
    public async Task IT_FE05B_18_ReceiptWithPackageSize_Anonymous_Returns401()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag50Id, _) = await SeedUnitAsync("bag50");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("AnonPkgReceipt"), kgId, null, null, 1m));

        using var anonClient = _factory.CreateClient();
        using var response = await PostReceiptAsync(anonClient, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 600_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion, bag50Id, 50m));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await CountMovementsAsync(item.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_FE05B_18_ReceiptWithPackageSize_CooperativeRepresentative_Returns403()
    {
        var (ownerClient, orchardId, _, _) = await SetupOwnerAsync(Roles.OrchardOwner);
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag50Id, _) = await SeedUnitAsync("bag50");
        var item = await CreateItemAsync(ownerClient, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("CoopRepPkgReceipt"), kgId, null, null, 1m));

        var (coopClient, _, _, _) = await SetupOwnerAsync(Roles.CooperativeRepresentative);
        using var response = await PostReceiptAsync(coopClient, orchardId, item.Id, new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-10), 1m, 600_000m, MovementSourceType.PrivatePurchase, null, item.RowVersion, bag50Id, 50m));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await CountMovementsAsync(item.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_FE05B_19_ReceiptExtraActorFields_NeverSpoofsActor()
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var (kgId, _) = await SeedUnitAsync("kg");
        var (bag50Id, _) = await SeedUnitAsync("bag50");
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, UniqueName("SpoofPkgReceipt"), kgId, null, null, 1m));

        var payload = new
        {
            receivedAt = Clock.GetUtcNow().AddMinutes(-10),
            packageQuantity = 2m,
            packagePrice = 600_000m,
            sourceType = "PrivatePurchase",
            note = "Package spoof test",
            rowVersion = item.RowVersion,
            packageUnitId = bag50Id,
            quantityPerPackage = 50m,
            userId = Guid.NewGuid(),
            actorId = Guid.NewGuid(),
            ownerId = Guid.NewGuid(),
            changedBy = Guid.NewGuid()
        };

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", payload);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityId == item.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            using var newVals = JsonDocument.Parse(history.NewValues!);
            Assert.That(newVals.RootElement.GetProperty("QuantityPerPackage").GetDecimal(), Is.EqualTo(50m));
            Assert.That(newVals.RootElement.GetProperty("PackageUnitId").GetGuid(), Is.EqualTo(bag50Id));
        });
    }
}
