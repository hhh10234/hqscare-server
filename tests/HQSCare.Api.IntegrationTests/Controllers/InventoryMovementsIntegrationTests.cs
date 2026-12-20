using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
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
public class InventoryMovementsIntegrationTests
{
    private static readonly DateTimeOffset Nov02 = new(2026, 11, 2, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Nov05 = new(2026, 11, 5, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Nov08 = new(2026, 11, 8, 3, 0, 0, TimeSpan.Zero);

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

    private static async Task<InventoryItemResponse> CreateMaterialItemAsync(
        HttpClient client, Guid orchardId, Guid unitId, string name = "Test Material")
    {
        var request = new CreateLocalMaterialRequest(name, unitId, 1.0m, null);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/materials", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.That(created, Is.Not.Null);

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{created!.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        return detail!;
    }

    private static async Task<InventoryItemResponse> CreateToolItemAsync(
        HttpClient client, Guid orchardId, Guid unitId, string name = "Test Tool")
    {
        var request = new CreateLocalToolRequest(name, unitId);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/tools", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.That(created, Is.Not.Null);

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{created!.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        return detail!;
    }

    private async Task SeedStockAsync(Guid itemId, Func<InventoryItem, Result> mutate)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.InventoryItems.SingleAsync(i => i.Id == itemId);
        var result = mutate(item);
        Assert.That(result.IsSuccess, Is.True, "Mutate must succeed.");
        await db.SaveChangesAsync();
    }

    private static async Task<InventoryItemResponse> GetItemAsync(HttpClient client, Guid orchardId, Guid itemId)
    {
        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{itemId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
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
        Assert.That(body.RootElement.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        Assert.That(body.RootElement.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        if (body.RootElement.TryGetProperty("detail", out var detailProp))
        {
            return detailProp.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response, string expectedField, string expectedValidationCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.BadRequest));
        Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(ValidationErrorCodes.ValidationFailed));
        Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var matchingError = validationErrors.FirstOrDefault(e =>
            string.Equals(e.GetProperty("field").GetString(), expectedField, StringComparison.OrdinalIgnoreCase));

        Assert.That(matchingError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Must have validation error for field '{expectedField}'.");
        Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(expectedValidationCode));
    }

    // =========================================================================
    // 1. STATUS GROUP
    // =========================================================================

    [Test]
    public async Task GetItems_MaterialsAndTools_ReturnQuantitiesByStatus()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Material Status Test");
        await SeedStockAsync(material.Id, m =>
        {
            var r1 = m.RecordStockReceipt(100m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            return m.ReserveMaterial(30m);
        });

        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Tool Status Test");
        await SeedStockAsync(tool.Id, t =>
        {
            var r1 = t.RecordToolPurchase(10, 50000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Damaged, 2, Nov02);
            if (r2.IsFailure)
            {
                return r2;
            }

            var r3 = t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Lost, 1, Nov02);
            if (r3.IsFailure)
            {
                return r3;
            }

            return t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Reserved, 2, Nov02);
        });

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.That(paged!.Metadata.TotalCount, Is.EqualTo(2));

        var matDto = paged.Items.Single(x => x.Id == material.Id);
        var toolDto = paged.Items.Single(x => x.Id == tool.Id);

        Assert.Multiple(() =>
        {
            Assert.That(matDto.OnHandQuantity, Is.EqualTo(100m));
            Assert.That(matDto.ReservedQuantity, Is.EqualTo(30m));
            Assert.That(matDto.AvailableQuantity, Is.EqualTo(70m));

            Assert.That(toolDto.AvailableQuantity, Is.EqualTo(5m));
            Assert.That(toolDto.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(toolDto.DamagedQuantity, Is.EqualTo(2m));
            Assert.That(toolDto.LostQuantity, Is.EqualTo(1m));
            Assert.That(toolDto.RetiredQuantity, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task GetItems_NegativeStockAndShortage_ExposeNegativeQuantities()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var matA = await CreateMaterialItemAsync(client, orchardId, unitId, "Negative Material A");
        await SeedStockAsync(matA.Id, m => m.ConsumeMaterial(15.5m, Nov02));

        var matB = await CreateMaterialItemAsync(client, orchardId, unitId, "Shortage Material B");
        await SeedStockAsync(matB.Id, m =>
        {
            var r1 = m.RecordStockReceipt(25m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = m.ReserveMaterial(25m);
            if (r2.IsFailure)
            {
                return r2;
            }

            return m.ConsumeMaterial(15m, Nov02);
        });

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        var dtoA = paged!.Items.Single(x => x.Id == matA.Id);
        var dtoB = paged.Items.Single(x => x.Id == matB.Id);

        Assert.Multiple(() =>
        {
            Assert.That(dtoA.OnHandQuantity, Is.EqualTo(-15.5m));
            Assert.That(dtoA.AvailableQuantity, Is.EqualTo(-15.5m));

            Assert.That(dtoB.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(dtoB.ReservedQuantity, Is.EqualTo(25m));
            Assert.That(dtoB.AvailableQuantity, Is.EqualTo(-15m));
        });
    }

    [Test]
    public async Task GetItems_OrchardWithoutItems_ReturnsEmptyPage()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items, Is.Empty);
            Assert.That(paged.Metadata.TotalCount, Is.EqualTo(0));
        });
    }

    // =========================================================================
    // 2. HISTORY GROUP
    // =========================================================================

    [Test]
    public async Task GetMovements_Material_ReturnsReceiptsAndAdjustmentsChronologically()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Chronological Material");

        var fresh1 = await GetItemAsync(client, orchardId, mat.Id);
        var req1 = new RecordMaterialStockReceiptRequest(
            Nov02, 10m, 100000m, MovementSourceType.PrivatePurchase, "First receipt", fresh1.RowVersion);
        using var res1 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/receipts", req1);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var fresh2 = await GetItemAsync(client, orchardId, mat.Id);
        var req2 = new RecordMaterialStockReceiptRequest(
            Nov05, 5m, 120000m, MovementSourceType.PrivatePurchase, "Second receipt", fresh2.RowVersion);
        using var res2 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/receipts", req2);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var fresh3 = await GetItemAsync(client, orchardId, mat.Id);
        var req3 = new RecordStockAdjustmentRequest(
            12m, StockAdjustmentReason.CountDifference, "Physical count difference", fresh3.RowVersion);
        using var res3 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/adjustments", req3);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(paged.Items, Has.Count.EqualTo(3));

            Assert.That(paged.Items[0].MovementType, Is.EqualTo(MovementType.Receipt));
            Assert.That(paged.Items[1].MovementType, Is.EqualTo(MovementType.Receipt));
            Assert.That(paged.Items[2].MovementType, Is.EqualTo(MovementType.Adjustment));

            Assert.That(paged.Items[0].MovementDate, Is.LessThanOrEqualTo(paged.Items[1].MovementDate));
            Assert.That(paged.Items[1].MovementDate, Is.LessThanOrEqualTo(paged.Items[2].MovementDate));

            // Receipt 1
            Assert.That(paged.Items[0].Quantity, Is.EqualTo(10m));
            Assert.That(paged.Items[0].PackageQuantity, Is.EqualTo(10m));
            Assert.That(paged.Items[0].UnitPrice, Is.EqualTo(100000m));
            Assert.That(paged.Items[0].Amount, Is.EqualTo(1000000m));
            Assert.That(paged.Items[0].SourceType, Is.EqualTo(MovementSourceType.PrivatePurchase));

            // Receipt 2
            Assert.That(paged.Items[1].Quantity, Is.EqualTo(5m));
            Assert.That(paged.Items[1].PackageQuantity, Is.EqualTo(5m));
            Assert.That(paged.Items[1].UnitPrice, Is.EqualTo(120000m));
            Assert.That(paged.Items[1].Amount, Is.EqualTo(600000m));
            Assert.That(paged.Items[1].SourceType, Is.EqualTo(MovementSourceType.PrivatePurchase));

            // Adjustment (delta: 12 - 15 = -3)
            Assert.That(paged.Items[2].Quantity, Is.EqualTo(-3m));
            Assert.That(paged.Items[2].Reason, Is.Not.Null);
            Assert.That(paged.Items[2].SourceType, Is.EqualTo(MovementSourceType.StockCorrection));
        });
    }

    [Test]
    public async Task GetMovements_Tool_ReturnsPurchaseAndStatusChanges()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "History Tool");

        var fresh1 = await GetItemAsync(client, orchardId, tool.Id);
        var purchaseReq = new RecordToolPurchaseRequest(Nov02, 10, 500000m, "Initial purchase", fresh1.RowVersion);
        using var res1 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", purchaseReq);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var fresh2 = await GetItemAsync(client, orchardId, tool.Id);
        var statusReq1 = new RecordToolStatusChangeRequest(
            3, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, "blade broken", fresh2.RowVersion);
        using var res2 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", statusReq1);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var fresh3 = await GetItemAsync(client, orchardId, tool.Id);
        var statusReq2 = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Available, "fixed blade", fresh3.RowVersion);
        using var res3 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", statusReq2);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/movements");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(paged.Items, Has.Count.EqualTo(3));

            Assert.That(paged.Items[0].MovementType, Is.EqualTo(MovementType.ToolPurchase));
            Assert.That(paged.Items[0].Quantity, Is.EqualTo(10m));
            Assert.That(paged.Items[0].FromToolStatus, Is.Null);
            Assert.That(paged.Items[0].ToToolStatus, Is.Null);

            Assert.That(paged.Items[1].MovementType, Is.EqualTo(MovementType.ToolStatusChange));
            Assert.That(paged.Items[1].Quantity, Is.EqualTo(3m));
            Assert.That(paged.Items[1].FromToolStatus, Is.EqualTo(ToolStatus.Available));
            Assert.That(paged.Items[1].ToToolStatus, Is.EqualTo(ToolStatus.Damaged));
            Assert.That(paged.Items[1].Note, Is.EqualTo("blade broken"));

            Assert.That(paged.Items[2].MovementType, Is.EqualTo(MovementType.ToolStatusChange));
            Assert.That(paged.Items[2].Quantity, Is.EqualTo(1m));
            Assert.That(paged.Items[2].FromToolStatus, Is.EqualTo(ToolStatus.Damaged));
            Assert.That(paged.Items[2].ToToolStatus, Is.EqualTo(ToolStatus.Available));
        });
    }

    [Test]
    public async Task GetMovements_Period_UsesVietnamDayBoundariesInclusive()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Boundary Material");

        var t1 = DateTimeOffset.Parse("2026-11-04T16:59:59Z", CultureInfo.InvariantCulture);
        var t2 = DateTimeOffset.Parse("2026-11-04T17:00:00Z", CultureInfo.InvariantCulture);
        var t3 = DateTimeOffset.Parse("2026-11-06T16:59:59Z", CultureInfo.InvariantCulture);
        var t4 = DateTimeOffset.Parse("2026-11-06T17:00:00Z", CultureInfo.InvariantCulture);

        await SeedStockAsync(mat.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, t1);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = m.RecordStockReceipt(1m, 1000m, t2);
            if (r2.IsFailure)
            {
                return r2;
            }

            var r3 = m.RecordStockReceipt(1m, 1000m, t3);
            if (r3.IsFailure)
            {
                return r3;
            }

            return m.RecordStockReceipt(1m, 1000m, t4);
        });

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?fromDate=2026-11-05&toDate=2026-11-06");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(paged.Items, Has.Count.EqualTo(2));
            Assert.That(paged.Items[0].MovementDate, Is.EqualTo(t2));
            Assert.That(paged.Items[1].MovementDate, Is.EqualTo(t3));
        });
    }

    [Test]
    public async Task GetMovements_OpenEndedPeriod_FiltersBySingleBound()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Open Ended Material");

        await SeedStockAsync(mat.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = m.RecordStockReceipt(1m, 1000m, Nov05);
            if (r2.IsFailure)
            {
                return r2;
            }

            return m.RecordStockReceipt(1m, 1000m, Nov08);
        });

        // ?fromDate=2026-11-05 -> Nov05 and Nov08
        using var fromResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?fromDate=2026-11-05");
        Assert.That(fromResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var fromPaged = await fromResp.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(fromPaged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(fromPaged!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(fromPaged.Items.Select(x => x.MovementDate), Is.EquivalentTo((DateTimeOffset[])[Nov05, Nov08]));
        });

        // ?toDate=2026-11-05 -> Nov02 and Nov05
        using var toResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?toDate=2026-11-05");
        Assert.That(toResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var toPaged = await toResp.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(toPaged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(toPaged!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(toPaged.Items.Select(x => x.MovementDate), Is.EquivalentTo((DateTimeOffset[])[Nov02, Nov05]));
        });

        // without parameters -> all 3
        using var allResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements");
        Assert.That(allResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var allPaged = await allResp.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(allPaged, Is.Not.Null);
        Assert.That(allPaged!.Metadata.TotalCount, Is.EqualTo(3));
    }

    [Test]
    public async Task GetMovements_SingleDayPeriod_ReturnsThatDayOnly()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Single Day Material");

        await SeedStockAsync(mat.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = m.RecordStockReceipt(1m, 1000m, Nov05);
            if (r2.IsFailure)
            {
                return r2;
            }

            return m.RecordStockReceipt(1m, 1000m, Nov08);
        });

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?fromDate=2026-11-05&toDate=2026-11-05");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(paged.Items, Has.Count.EqualTo(1));
            Assert.That(paged.Items[0].MovementDate, Is.EqualTo(Nov05));
        });
    }

    [Test]
    public async Task GetMovements_Pagination_ReturnsStablePagesAndMetadata()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Pagination Material");

        var nov09 = new DateTimeOffset(2026, 11, 9, 3, 0, 0, TimeSpan.Zero);
        await SeedStockAsync(mat.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = m.RecordStockReceipt(2m, 2000m, Nov05);
            if (r2.IsFailure)
            {
                return r2;
            }

            var r3 = m.RecordStockReceipt(3m, 3000m, Nov05);
            if (r3.IsFailure)
            {
                return r3;
            }

            var r4 = m.RecordStockReceipt(4m, 4000m, Nov08);
            if (r4.IsFailure)
            {
                return r4;
            }

            return m.RecordStockReceipt(5m, 5000m, nov09);
        });

        // Page 1
        using var res1 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageSize=2&pageNumber=1");
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var p1 = await res1.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(p1, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(p1!.Items, Has.Count.EqualTo(2));
            Assert.That(p1.Metadata.TotalCount, Is.EqualTo(5));
            Assert.That(p1.Metadata.TotalPages, Is.EqualTo(3));
            Assert.That(p1.Metadata.HasPreviousPage, Is.False);
            Assert.That(p1.Metadata.HasNextPage, Is.True);
        });

        // Page 2
        using var res2 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageSize=2&pageNumber=2");
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var p2 = await res2.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(p2, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(p2!.Items, Has.Count.EqualTo(2));
            Assert.That(p2.Metadata.TotalCount, Is.EqualTo(5));
            Assert.That(p2.Metadata.TotalPages, Is.EqualTo(3));
            Assert.That(p2.Metadata.HasPreviousPage, Is.True);
            Assert.That(p2.Metadata.HasNextPage, Is.True);
        });

        // Page 3
        using var res3 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageSize=2&pageNumber=3");
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var p3 = await res3.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(p3, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(p3!.Items, Has.Count.EqualTo(1));
            Assert.That(p3.Metadata.TotalCount, Is.EqualTo(5));
            Assert.That(p3.Metadata.TotalPages, Is.EqualTo(3));
            Assert.That(p3.Metadata.HasPreviousPage, Is.True);
            Assert.That(p3.Metadata.HasNextPage, Is.False);
        });

        // Page All (pageSize=100)
        using var resAll = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageSize=100");
        Assert.That(resAll.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pAll = await resAll.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(pAll, Is.Not.Null);
        Assert.That(pAll!.Items, Has.Count.EqualTo(5));

        var concatenatedIds = p1!.Items.Concat(p2!.Items).Concat(p3!.Items).Select(x => x.Id).ToList();
        var allIds = pAll.Items.Select(x => x.Id).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(concatenatedIds, Is.EqualTo(allIds));
            Assert.That(allIds.Distinct().Count(), Is.EqualTo(5));
        });

        for (int i = 0; i < pAll.Items.Count - 1; i++)
        {
            Assert.That(pAll.Items[i].MovementDate, Is.LessThanOrEqualTo(pAll.Items[i + 1].MovementDate));
        }

        // Call pageNumber=2 again
        using var res2Again = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageSize=2&pageNumber=2");
        Assert.That(res2Again.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var p2Again = await res2Again.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(p2Again, Is.Not.Null);
        Assert.That(p2Again!.Items.Select(x => x.Id), Is.EqualTo(p2.Items.Select(x => x.Id)));
    }

    [Test]
    public async Task GetMovements_ItemWithoutMovements_ReturnsEmptyPage()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "No Movements Item");

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items, Is.Empty);
            Assert.That(paged.Metadata.TotalCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMovements_PeriodWithoutMovements_ReturnsEmptyPage()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Period Empty Material");

        await SeedStockAsync(mat.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = m.RecordStockReceipt(1m, 1000m, Nov05);
            if (r2.IsFailure)
            {
                return r2;
            }

            return m.RecordStockReceipt(1m, 1000m, Nov08);
        });

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?fromDate=2026-10-01&toDate=2026-10-31");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items, Is.Empty);
            Assert.That(paged.Metadata.TotalCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMovements_RetiredItem_StillReturnsHistory()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Retired Material History");

        await SeedStockAsync(mat.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            return m.RecordStockReceipt(1m, 1000m, Nov05);
        });

        var fresh = await GetItemAsync(client, orchardId, mat.Id);
        using var retireResp = await client.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{mat.Id}/status",
            new UpdateInventoryItemStatusRequest(false, fresh.RowVersion));
        Assert.That(retireResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var retiredItem = await GetItemAsync(client, orchardId, mat.Id);
        Assert.That(retiredItem.Status, Is.EqualTo(InventoryItemStatus.Retired));

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(paged!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(paged.Items, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task GetMovements_OtherItemsInSameOrchard_AreExcluded()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var matA = await CreateMaterialItemAsync(client, orchardId, unitId, "Item A Scope");
        var matB = await CreateMaterialItemAsync(client, orchardId, unitId, "Item B Scope");

        await SeedStockAsync(matA.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            return m.RecordStockReceipt(1m, 1000m, Nov05);
        });

        await SeedStockAsync(matB.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = m.RecordStockReceipt(1m, 1000m, Nov05);
            if (r2.IsFailure)
            {
                return r2;
            }

            return m.RecordStockReceipt(1m, 1000m, Nov08);
        });

        List<Guid> expectedIdsA;
        List<Guid> idsB;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            expectedIdsA = await db.InventoryMovements
                .Where(m => m.InventoryItemId == matA.Id)
                .Select(m => m.Id)
                .ToListAsync();
            idsB = await db.InventoryMovements
                .Where(m => m.InventoryItemId == matB.Id)
                .Select(m => m.Id)
                .ToListAsync();
        }

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{matA.Id}/movements");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<InventoryMovementResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        var returnedIds = paged!.Items.Select(x => x.Id).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(paged.Items, Has.Count.EqualTo(2));
            Assert.That(returnedIds, Is.EquivalentTo(expectedIdsA));
            Assert.That(returnedIds, Has.None.Matches<Guid>(id => idsB.Contains(id)));
        });
    }

    [Test]
    public async Task GetMovements_DoesNotChangeAnyData()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "ReadOnly Item");

        await SeedStockAsync(mat.Id, m =>
        {
            var r1 = m.RecordStockReceipt(1m, 1000m, Nov02);
            if (r1.IsFailure)
            {
                return r1;
            }

            return m.RecordStockReceipt(1m, 1000m, Nov05);
        });

        byte[] initialRowVersion;
        int initialMovementsCount;
        int initialHistoryCount;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var item = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == mat.Id);
            initialRowVersion = item.RowVersion;
            initialMovementsCount = await db.InventoryMovements.AsNoTracking().CountAsync(m => m.InventoryItemId == mat.Id);
            initialHistoryCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == mat.Id);
        }

        using var listResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items");
        Assert.That(listResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var movResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements");
        Assert.That(movResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var item = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == mat.Id);
            var movementsCount = await db.InventoryMovements.AsNoTracking().CountAsync(m => m.InventoryItemId == mat.Id);
            var historyCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == mat.Id);

            Assert.Multiple(() =>
            {
                Assert.That(item.RowVersion.SequenceEqual(initialRowVersion), Is.True);
                Assert.That(movementsCount, Is.EqualTo(initialMovementsCount));
                Assert.That(historyCount, Is.EqualTo(initialHistoryCount));
            });
        }
    }

    // =========================================================================
    // 3. VALIDATION GROUP
    // =========================================================================

    [Test]
    public async Task GetMovements_ToDateBeforeFromDate_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Validation Item 15");

        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?fromDate=2026-11-10&toDate=2026-11-09");
        await AssertValidationErrorAsync(response, "toDate", InventoryItemValidationCodes.ToDateBeforeFromDate);
    }

    [Test]
    public async Task GetMovements_DateOutOfSupportedRange_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Validation Item 16");

        using var resp1 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?fromDate=1999-12-31");
        await AssertValidationErrorAsync(resp1, "fromDate", InventoryItemValidationCodes.FromDateOutOfRange);

        using var resp2 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?toDate=2101-01-01");
        await AssertValidationErrorAsync(resp2, "toDate", InventoryItemValidationCodes.ToDateOutOfRange);
    }

    [Test]
    public async Task GetMovements_MalformedQueryValues_Returns400InvalidInputType()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Validation Item 17");

        using var resp1 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?fromDate=abc");
        await AssertValidationErrorAsync(resp1, "fromDate", ApiErrorCodes.InvalidInputType);
        var body1 = await resp1.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(body1, Does.Not.Contain("System."));
            Assert.That(body1, Does.Not.Contain("DateOnly"));
        });

        using var resp2 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageNumber=x");
        await AssertValidationErrorAsync(resp2, "pageNumber", ApiErrorCodes.InvalidInputType);
        var body2 = await resp2.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(body2, Does.Not.Contain("System."));
            Assert.That(body2, Does.Not.Contain("DateOnly"));
        });
    }

    [Test]
    public async Task GetMovements_InvalidPaging_Returns400()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Validation Item 18");

        using var resp1 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageNumber=0");
        await AssertValidationErrorAsync(resp1, "pageNumber", CommonValidationCodes.PageNumberOutOfRange);

        using var resp2 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageSize=0");
        await AssertValidationErrorAsync(resp2, "pageSize", CommonValidationCodes.PageSizeOutOfRange);

        using var resp3 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements?pageSize=101");
        await AssertValidationErrorAsync(resp3, "pageSize", CommonValidationCodes.PageSizeOutOfRange);
    }

    // =========================================================================
    // 4. ACCESS + CONTRACT GROUP
    // =========================================================================

    [Test]
    public async Task GetMovements_Anonymous_Returns401()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Auth Item 19");

        await SeedStockAsync(mat.Id, m => m.RecordStockReceipt(1m, 1000m, Nov02));

        using var anonClient = _factory.CreateClient();
        using var response = await anonClient.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements");
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, ApiErrorCodes.Unauthorized);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.TryGetProperty("items", out _), Is.False);
    }

    [Test]
    public async Task GetMovements_CooperativeRepresentative_Returns403()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var mat = await CreateMaterialItemAsync(client, orchardId, unitId, "Auth Item 20");

        await SeedStockAsync(mat.Id, m => m.RecordStockReceipt(1m, 1000m, Nov02));

        var (repClient, _, _, _) = await SetupOwnerAsync(Roles.CooperativeRepresentative);
        using var response = await repClient.GetAsync($"/api/orchards/{orchardId}/inventory-items/{mat.Id}/movements");
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, ApiErrorCodes.Forbidden);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.TryGetProperty("items", out _), Is.False);
    }

    [Test]
    public async Task GetMovements_OrchardOfAnotherOwnerOrMissing_Returns404()
    {
        var (clientA, orchardAId, _, _) = await SetupOwnerAsync();
        var (clientB, _, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var matA = await CreateMaterialItemAsync(clientA, orchardAId, unitId, "Owner Scope Item");

        await SeedStockAsync(matA.Id, m => m.RecordStockReceipt(1m, 1000m, Nov02));

        using var respOther = await clientB.GetAsync($"/api/orchards/{orchardAId}/inventory-items/{matA.Id}/movements");
        await AssertProblemAsync(respOther, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(orchardAId).Code);

        var missingOrchardId = Guid.NewGuid();
        using var respMissing = await clientB.GetAsync($"/api/orchards/{missingOrchardId}/inventory-items/{matA.Id}/movements");
        await AssertProblemAsync(respMissing, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(missingOrchardId).Code);

        using var docOther = JsonDocument.Parse(await respOther.Content.ReadAsStringAsync());
        using var docMissing = JsonDocument.Parse(await respMissing.Content.ReadAsStringAsync());

        var propsOther = docOther.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToList();
        var propsMissing = docMissing.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(propsOther, Is.EqualTo(propsMissing));
            Assert.That(docOther.RootElement.TryGetProperty("items", out _), Is.False);
            Assert.That(docMissing.RootElement.TryGetProperty("items", out _), Is.False);
        });
    }

    [Test]
    public async Task GetMovements_ItemMissingOrFromAnotherOrchard_Returns404()
    {
        var (clientA, orchardAId, _, _) = await SetupOwnerAsync();
        var (clientB, orchardBId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var matB = await CreateMaterialItemAsync(clientB, orchardBId, unitId, "Item in B");

        await SeedStockAsync(matB.Id, m => m.RecordStockReceipt(1m, 1000m, Nov02));

        var missingItemId = Guid.NewGuid();
        using var respMissing = await clientA.GetAsync($"/api/orchards/{orchardAId}/inventory-items/{missingItemId}/movements");
        await AssertProblemAsync(respMissing, HttpStatusCode.NotFound, InventoryItemErrors.NotFound(missingItemId).Code);

        using var respCross = await clientA.GetAsync($"/api/orchards/{orchardAId}/inventory-items/{matB.Id}/movements");
        await AssertProblemAsync(respCross, HttpStatusCode.NotFound, InventoryItemErrors.NotFound(matB.Id).Code);

        using var docMissing = JsonDocument.Parse(await respMissing.Content.ReadAsStringAsync());
        using var docCross = JsonDocument.Parse(await respCross.Content.ReadAsStringAsync());

        Assert.Multiple(() =>
        {
            Assert.That(docMissing.RootElement.TryGetProperty("items", out _), Is.False);
            Assert.That(docCross.RootElement.TryGetProperty("items", out _), Is.False);
        });
    }

    [Test]
    public async Task GetMovements_OpenApi_DeclaresOperationSchemasAndErrors()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        var movementPath = root.GetProperty("paths")
            .GetProperty("/api/orchards/{orchardId}/inventory-items/{itemId}/movements");
        var getOperation = movementPath.GetProperty("get");

        Assert.That(getOperation.GetProperty("operationId").GetString(), Is.EqualTo("InventoryItems_GetMovements"));

        var parameterNames = getOperation.GetProperty("parameters").EnumerateArray()
            .Where(p => p.GetProperty("in").GetString() == "query")
            .Select(p => p.GetProperty("name").GetString())
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(parameterNames, Does.Contain("fromDate"));
            Assert.That(parameterNames, Does.Contain("toDate"));
            Assert.That(parameterNames, Does.Contain("pageNumber"));
            Assert.That(parameterNames, Does.Contain("pageSize"));
        });

        var responses = getOperation.GetProperty("responses");
        Assert.Multiple(() =>
        {
            Assert.That(responses.GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _), Is.True);
            Assert.That(responses.GetProperty("400").GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
            Assert.That(responses.GetProperty("401").GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
            Assert.That(responses.GetProperty("403").GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
            Assert.That(responses.GetProperty("404").GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
        });

        var schemas = root.GetProperty("components").GetProperty("schemas");
        Assert.Multiple(() =>
        {
            Assert.That(schemas.TryGetProperty("InventoryMovementResponse", out _), Is.True);
            Assert.That(schemas.TryGetProperty("MovementType", out _), Is.True);
            Assert.That(schemas.TryGetProperty("ToolStatus", out _), Is.True);
        });

        var movementTypeSchema = schemas.GetProperty("MovementType");
        var enumValues = movementTypeSchema.GetProperty("enum").EnumerateArray()
            .Select(e => e.GetString())
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(enumValues, Does.Contain("Receipt"));
            Assert.That(enumValues, Does.Contain("ToolStatusChange"));
        });
    }
}
