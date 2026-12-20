using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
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
public class StockAdjustmentsIntegrationTests
{
    private static readonly DateTimeOffset SeedDate = new(2026, 11, 1, 1, 0, 0, TimeSpan.Zero);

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

    private async Task<(InventoryItem Item, int UpdateHistoryCount)> ReloadAsync(Guid itemId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == itemId);
        var updateHistoryCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == itemId && h.Action == "Update");
        return (item, updateHistoryCount);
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
    // 1. INCREASE, DECREASE AND MATCH (TC71-01)
    // =========================================================================

    [TestCase("12.5", "2.5")]
    [TestCase("7.25", "-2.75")]
    public async Task RecordAdjustment_IncreaseAndDecrease_UpdatesStockAndCreatesMovementAndHistory(
        string physicalStr, string deltaExpectedStr)
    {
        var physicalQuantity = decimal.Parse(physicalStr, CultureInfo.InvariantCulture);
        var expectedDelta = decimal.Parse(deltaExpectedStr, CultureInfo.InvariantCulture);

        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, $"Adjust Stock {physicalStr}");

        await SeedStockAsync(material.Id, m => m.RecordStockReceipt(10m, 50000m, SeedDate));

        var beforeDto = await GetItemAsync(client, orchardId, material.Id);
        Assert.That(beforeDto.OnHandQuantity, Is.EqualTo(10m));

        var request = new RecordStockAdjustmentRequest(
            physicalQuantity,
            StockAdjustmentReason.CountDifference,
            null,
            beforeDto.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", request, JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentLength ?? 0, Is.EqualTo(0));
            Assert.That(response.Headers.Location, Is.Null, "Success must not return Location header.");
        });

        var afterDto = await GetItemAsync(client, orchardId, material.Id);
        Assert.Multiple(() =>
        {
            Assert.That(afterDto.OnHandQuantity, Is.EqualTo(physicalQuantity));
            Assert.That(afterDto.RowVersion, Has.Length.EqualTo(8));
            Assert.That(afterDto.RowVersion, Is.Not.EqualTo(beforeDto.RowVersion), "RowVersion must change after adjustment.");
        });

        var (reloaded, historyCount) = await ReloadAsync(material.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Movements, Has.Count.EqualTo(2), "Exactly 2 movements (Receipt + Adjustment).");

            var adjustmentMovement = reloaded.Movements.Single(m => m.MovementType == MovementType.Adjustment);
            Assert.That(adjustmentMovement.Quantity, Is.EqualTo(expectedDelta));
            Assert.That(adjustmentMovement.SourceType, Is.EqualTo(MovementSourceType.StockCorrection));
            Assert.That(adjustmentMovement.SourceReferenceId, Is.Null);
            Assert.That(adjustmentMovement.Reason, Is.EqualTo(nameof(StockAdjustmentReason.CountDifference)));
            Assert.That(adjustmentMovement.Note, Is.Null);

            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(50000m));
            Assert.That(historyCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RecordAdjustment_WhenPhysicalEqualsOnHand_Returns400AdjustmentNoChangeWithoutWriting()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var materialA = await CreateMaterialItemAsync(client, orchardId, unitId, "Adjust Match Material A");

        await SeedStockAsync(materialA.Id, m => m.RecordStockReceipt(10m, 50000m, SeedDate));
        var beforeDto = await GetItemAsync(client, orchardId, materialA.Id);
        Assert.That(beforeDto.OnHandQuantity, Is.EqualTo(10m));

        var requestMatch = new RecordStockAdjustmentRequest(
            10m,
            StockAdjustmentReason.CountDifference,
            null,
            beforeDto.RowVersion);

        using var response1 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{materialA.Id}/adjustments", requestMatch, JsonOptions);
        await AssertProblemAsync(response1, HttpStatusCode.BadRequest, InventoryItemErrors.AdjustmentNoChange.Code);

        var afterDto1 = await GetItemAsync(client, orchardId, materialA.Id);
        Assert.Multiple(() =>
        {
            Assert.That(afterDto1.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(afterDto1.RowVersion, Is.EqualTo(beforeDto.RowVersion), "RowVersion must remain unchanged after rejected adjustment.");
        });

        var (reloadedA1, historyCountA1) = await ReloadAsync(materialA.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedA1.Movements, Has.Count.EqualTo(1));
            Assert.That(reloadedA1.Movements.Single().MovementType, Is.EqualTo(MovementType.Receipt));
            Assert.That(historyCountA1, Is.EqualTo(0));
        });

        var requestTrailingZeros = new RecordStockAdjustmentRequest(
            10.0000m,
            StockAdjustmentReason.CountDifference,
            null,
            beforeDto.RowVersion);

        using var response2 = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{materialA.Id}/adjustments", requestTrailingZeros, JsonOptions);
        await AssertProblemAsync(response2, HttpStatusCode.BadRequest, InventoryItemErrors.AdjustmentNoChange.Code);

        var (reloadedA2, historyCountA2) = await ReloadAsync(materialA.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedA2.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(reloadedA2.Movements, Has.Count.EqualTo(1));
            Assert.That(historyCountA2, Is.EqualTo(0));
        });

        var materialB = await CreateMaterialItemAsync(client, orchardId, unitId, "Adjust Match Material B");
        Assert.That(materialB.OnHandQuantity, Is.EqualTo(0m));

        var requestB = new RecordStockAdjustmentRequest(
            0m,
            StockAdjustmentReason.CountDifference,
            null,
            materialB.RowVersion);

        using var responseB = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{materialB.Id}/adjustments", requestB, JsonOptions);
        await AssertProblemAsync(responseB, HttpStatusCode.BadRequest, InventoryItemErrors.AdjustmentNoChange.Code);

        var (reloadedB, historyCountB) = await ReloadAsync(materialB.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedB.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(reloadedB.Movements, Is.Empty);
            Assert.That(historyCountB, Is.EqualTo(0));
        });
    }

    // =========================================================================
    // 2. VALUATION (TC71-02)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_Valuation_PositiveWithWacValuedOtherwiseNull()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        // Case (a): Seed receipt 10 @ 12.3456 -> WAC 12.3456; physical 12.5 (delta 2.5 > 0) -> UnitPrice 12.3456, Amount 30.86
        var matA = await CreateMaterialItemAsync(client, orchardId, unitId, "Material Valued A");
        await SeedStockAsync(matA.Id, m => m.RecordStockReceipt(10m, 12.3456m, SeedDate));
        var dtoA = await GetItemAsync(client, orchardId, matA.Id);
        var reqA = new RecordStockAdjustmentRequest(12.5m, StockAdjustmentReason.CountDifference, null, dtoA.RowVersion);
        using var resA = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{matA.Id}/adjustments", reqA, JsonOptions);
        Assert.That(resA.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Case (b): No seed (OnHand 0, WAC null); physical 5 (delta 5 > 0) -> UnitPrice/Amount null, WAC null
        var matB = await CreateMaterialItemAsync(client, orchardId, unitId, "Material Valued B");
        var dtoB = await GetItemAsync(client, orchardId, matB.Id);
        var reqB = new RecordStockAdjustmentRequest(5m, StockAdjustmentReason.CountDifference, null, dtoB.RowVersion);
        using var resB = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{matB.Id}/adjustments", reqB, JsonOptions);
        Assert.That(resB.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Case (c): Seed receipt 10 @ 12.3456; physical 4 (delta -6 <= 0) -> UnitPrice/Amount null, WAC kept
        var matC = await CreateMaterialItemAsync(client, orchardId, unitId, "Material Valued C");
        await SeedStockAsync(matC.Id, m => m.RecordStockReceipt(10m, 12.3456m, SeedDate));
        var dtoC = await GetItemAsync(client, orchardId, matC.Id);
        var reqC = new RecordStockAdjustmentRequest(4m, StockAdjustmentReason.CountDifference, null, dtoC.RowVersion);
        using var resC = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{matC.Id}/adjustments", reqC, JsonOptions);
        Assert.That(resC.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // SQL reload checks
        var (reloadedA, _) = await ReloadAsync(matA.Id);
        var adjA = reloadedA.Movements.Single(m => m.MovementType == MovementType.Adjustment);
        Assert.Multiple(() =>
        {
            Assert.That(adjA.UnitPrice, Is.EqualTo(12.3456m));
            Assert.That(adjA.Amount, Is.EqualTo(30.86m));
            Assert.That(reloadedA.WeightedAverageCost, Is.EqualTo(12.3456m));
        });

        var (reloadedB, _) = await ReloadAsync(matB.Id);
        var adjB = reloadedB.Movements.Single(m => m.MovementType == MovementType.Adjustment);
        Assert.Multiple(() =>
        {
            Assert.That(adjB.UnitPrice, Is.Null);
            Assert.That(adjB.Amount, Is.Null);
            Assert.That(reloadedB.WeightedAverageCost, Is.Null);
        });

        var (reloadedC, _) = await ReloadAsync(matC.Id);
        var adjC = reloadedC.Movements.Single(m => m.MovementType == MovementType.Adjustment);
        Assert.Multiple(() =>
        {
            Assert.That(adjC.UnitPrice, Is.Null);
            Assert.That(adjC.Amount, Is.Null);
            Assert.That(reloadedC.WeightedAverageCost, Is.EqualTo(12.3456m));
        });
    }

    // =========================================================================
    // 3. FROM NEGATIVE ONHAND (TC71-07)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_FromNegativeOnHand_SetsAbsoluteCount()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Negative OnHand Material");

        await SeedStockAsync(material.Id, m => m.ConsumeMaterial(3m, SeedDate));

        var beforeDto = await GetItemAsync(client, orchardId, material.Id);
        Assert.That(beforeDto.OnHandQuantity, Is.EqualTo(-3m));

        var request = new RecordStockAdjustmentRequest(5m, StockAdjustmentReason.CountDifference, null, beforeDto.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var afterDto = await GetItemAsync(client, orchardId, material.Id);
        Assert.That(afterDto.OnHandQuantity, Is.EqualTo(5m));

        var (reloaded, _) = await ReloadAsync(material.Id);
        var adj = reloaded.Movements.Single(m => m.MovementType == MovementType.Adjustment);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(5m));
            Assert.That(adj.Quantity, Is.EqualTo(8m));
        });
    }

    // =========================================================================
    // 4. PHYSICAL BELOW RESERVED (TC71-07)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_PhysicalBelowReserved_AllowsNegativeAvailableAndKeepsReserved()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Below Reserved Material");

        await SeedStockAsync(material.Id, m =>
        {
            var r1 = m.RecordStockReceipt(10m, 1000m, SeedDate);
            if (r1.IsFailure)
            {
                return r1;
            }

            return m.ReserveMaterial(6m);
        });

        var beforeDto = await GetItemAsync(client, orchardId, material.Id);
        Assert.Multiple(() =>
        {
            Assert.That(beforeDto.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(beforeDto.ReservedQuantity, Is.EqualTo(6m));
            Assert.That(beforeDto.AvailableQuantity, Is.EqualTo(4m));
        });

        var request = new RecordStockAdjustmentRequest(2m, StockAdjustmentReason.CountDifference, null, beforeDto.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var afterDto = await GetItemAsync(client, orchardId, material.Id);
        Assert.Multiple(() =>
        {
            Assert.That(afterDto.OnHandQuantity, Is.EqualTo(2m));
            Assert.That(afterDto.ReservedQuantity, Is.EqualTo(6m));
            Assert.That(afterDto.AvailableQuantity, Is.EqualTo(-4m));
        });
    }

    // =========================================================================
    // 5. FIELD VALIDATION CODES (TC71-03, TC71-04)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_Validation_ReturnsFieldCodes()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Validation Field Material");

        var url = $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments";

        // 1. physicalQuantity: -1 -> OutOfRange
        var reqNegative = new RecordStockAdjustmentRequest(-1m, StockAdjustmentReason.CountDifference, null, material.RowVersion);
        using var resNeg = await client.PostAsJsonAsync(url, reqNegative, JsonOptions);
        await AssertValidationErrorAsync(resNeg, "physicalQuantity", InventoryItemValidationCodes.PhysicalQuantityOutOfRange);

        // 2. physicalQuantity: 1.23456 -> OutOfRange
        var reqScale = new RecordStockAdjustmentRequest(1.23456m, StockAdjustmentReason.CountDifference, null, material.RowVersion);
        using var resScale = await client.PostAsJsonAsync(url, reqScale, JsonOptions);
        await AssertValidationErrorAsync(resScale, "physicalQuantity", InventoryItemValidationCodes.PhysicalQuantityOutOfRange);

        // 3. reason: Other without note (null) -> NoteRequiredForOtherReason
        var reqOtherNullNote = new RecordStockAdjustmentRequest(10m, StockAdjustmentReason.Other, null, material.RowVersion);
        using var resOtherNull = await client.PostAsJsonAsync(url, reqOtherNullNote, JsonOptions);
        await AssertValidationErrorAsync(resOtherNull, "note", InventoryItemValidationCodes.NoteRequiredForOtherReason);

        // 4. reason: Other with whitespace note -> NoteRequiredForOtherReason
        var reqOtherWsNote = new RecordStockAdjustmentRequest(10m, StockAdjustmentReason.Other, "   ", material.RowVersion);
        using var resOtherWs = await client.PostAsJsonAsync(url, reqOtherWsNote, JsonOptions);
        await AssertValidationErrorAsync(resOtherWs, "note", InventoryItemValidationCodes.NoteRequiredForOtherReason);

        // 5. note: 501 chars -> NoteTooLong
        var longNote = new string('A', 501);
        var reqLongNote = new RecordStockAdjustmentRequest(10m, StockAdjustmentReason.CountDifference, longNote, material.RowVersion);
        using var resLongNote = await client.PostAsJsonAsync(url, reqLongNote, JsonOptions);
        await AssertValidationErrorAsync(resLongNote, "note", InventoryItemValidationCodes.NoteTooLong);

        // 6. rowVersion: 7 bytes -> RowVersionInvalidFormat
        var reqShortVer = new RecordStockAdjustmentRequest(10m, StockAdjustmentReason.CountDifference, null, [1, 2, 3, 4, 5, 6, 7]);
        using var resShortVer = await client.PostAsJsonAsync(url, reqShortVer, JsonOptions);
        await AssertValidationErrorAsync(resShortVer, "rowVersion", InventoryItemValidationCodes.RowVersionInvalidFormat);
    }

    // =========================================================================
    // 6. JSON OMISSION, NULL AND UNKNOWN ENUM (TC71-03, TC71-04)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_Validation_JsonOmissionNullAndUnknownEnum()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Omission Validation Material");

        var validRowVersionBase64 = Convert.ToBase64String(material.RowVersion);
        var url = $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments";

        // 1. Missing physicalQuantity
        using var noQtyContent = new StringContent(
            $$"""{"reason":"CountDifference","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resNoQty = await client.PostAsync(url, noQtyContent);
        await AssertValidationErrorAsync(resNoQty, "physicalQuantity", InventoryItemValidationCodes.PhysicalQuantityRequired);

        // 2. physicalQuantity: null
        using var nullQtyContent = new StringContent(
            $$"""{"physicalQuantity":null,"reason":"CountDifference","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resNullQty = await client.PostAsync(url, nullQtyContent);
        await AssertValidationErrorAsync(resNullQty, "physicalQuantity", InventoryItemValidationCodes.PhysicalQuantityRequired);

        // 3. Missing reason
        using var noReasonContent = new StringContent(
            $$"""{"physicalQuantity":10,"note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resNoReason = await client.PostAsync(url, noReasonContent);
        await AssertValidationErrorAsync(resNoReason, "reason", InventoryItemValidationCodes.ReasonRequired);

        // 4. reason: "Stolen" (chuỗi lạ) -> 400 Common.InvalidInputType
        using var unknownReasonContent = new StringContent(
            $$"""{"physicalQuantity":10,"reason":"Stolen","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resUnknownReason = await client.PostAsync(url, unknownReasonContent);
        await AssertValidationErrorAsync(resUnknownReason, "reason", ApiErrorCodes.InvalidInputType);

        // 4b. reason: 99 (numeric value outside the enum) -> InventoryItem.Reason.InvalidValue
        using var numericReasonContent = new StringContent(
            $$"""{"physicalQuantity":10,"reason":99,"note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resNumericReason = await client.PostAsync(url, numericReasonContent);
        await AssertValidationErrorAsync(resNumericReason, "reason", InventoryItemValidationCodes.ReasonInvalidValue);

        // 5. physicalQuantity: "5" (chuỗi) -> 400 Common.InvalidInputType
        using var stringQtyContent = new StringContent(
            $$"""{"physicalQuantity":"5","reason":"CountDifference","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resStringQty = await client.PostAsync(url, stringQtyContent);
        await AssertValidationErrorAsync(resStringQty, "physicalQuantity", ApiErrorCodes.InvalidInputType);

        // Verify fresh DB: OnHand + movements count unchanged
        var (reloaded, _) = await ReloadAsync(material.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(material.OnHandQuantity));
            Assert.That(reloaded.Movements, Is.Empty);
        });
    }

    // =========================================================================
    // 7. ACCEPTED VARIATIONS (TC71-03, TC71-04)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_AcceptedVariations_ZeroTrailingZerosEveryReason()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Variations Material");

        await SeedStockAsync(material.Id, m => m.RecordStockReceipt(10m, 1000m, SeedDate));
        var initialDto = await GetItemAsync(client, orchardId, material.Id);

        var url = $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments";

        // 1. physical: 0m
        var reqZero = new RecordStockAdjustmentRequest(0m, StockAdjustmentReason.CountDifference, null, initialDto.RowVersion);
        using var resZero = await client.PostAsJsonAsync(url, reqZero, JsonOptions);
        Assert.That(resZero.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 2. physical: 1.50000m
        var dto1 = await GetItemAsync(client, orchardId, material.Id);
        var reqTrailing = new RecordStockAdjustmentRequest(1.50000m, StockAdjustmentReason.CountDifference, null, dto1.RowVersion);
        using var resTrailing = await client.PostAsJsonAsync(url, reqTrailing, JsonOptions);
        Assert.That(resTrailing.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. All 7 reasons sequentially
        var reasons = new[]
        {
            StockAdjustmentReason.CountDifference,
            StockAdjustmentReason.Spoilage,
            StockAdjustmentReason.Damaged,
            StockAdjustmentReason.Lost,
            StockAdjustmentReason.UnrecordedPriorUsage,
            StockAdjustmentReason.DataEntryCorrection,
            StockAdjustmentReason.Other
        };

        var currentOnHand = 1.50000m;
        foreach (var reason in reasons)
        {
            var dto = await GetItemAsync(client, orchardId, material.Id);
            currentOnHand += 1m;
            var note = reason == StockAdjustmentReason.Other ? "  Found extra bags  " : null;
            var reqReason = new RecordStockAdjustmentRequest(currentOnHand, reason, note, dto.RowVersion);
            using var resReason = await client.PostAsJsonAsync(url, reqReason, JsonOptions);
            Assert.That(resReason.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Reason {reason} must succeed.");
        }

        var (reloaded, _) = await ReloadAsync(material.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Movements, Has.Count.EqualTo(10));
            Assert.That(reloaded.Movements.Count(m => m.MovementType == MovementType.Adjustment), Is.EqualTo(9));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(currentOnHand));

            var otherMovement = reloaded.Movements.Single(m => m.Reason == nameof(StockAdjustmentReason.Other));
            Assert.That(otherMovement.Reason, Is.EqualTo(nameof(StockAdjustmentReason.Other)));
            Assert.That(otherMovement.Note, Is.EqualTo("Found extra bags"), "Note must be trimmed.");
        });
    }

    // =========================================================================
    // 8. SECURITY (TC71-05)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_Security_AuthenticationAndAuthorization()
    {
        var (client, orchardAId, _, _) = await SetupOwnerAsync();
        var (clientB, orchardBId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var materialInA = await CreateMaterialItemAsync(client, orchardAId, unitId, "Security Material A");
        var materialInB = await CreateMaterialItemAsync(clientB, orchardBId, unitId, "Security Material B");

        var validReq = new RecordStockAdjustmentRequest(
            5m, StockAdjustmentReason.CountDifference, null, materialInA.RowVersion);

        // 1. Anonymous -> 401
        using var anonClient = _factory.CreateClient();
        var anonRes = await anonClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{materialInA.Id}/adjustments", validReq, JsonOptions);
        Assert.That(anonRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 2. Invalid JWT -> 401
        using var invalidTokenClient = _factory.CreateClient();
        invalidTokenClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");
        var invalidTokenRes = await invalidTokenClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{materialInA.Id}/adjustments", validReq, JsonOptions);
        Assert.That(invalidTokenRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 3. Non-owner role (CooperativeRepresentative) -> 403
        var (nonOwnerClient, _, _, _) = await SetupOwnerAsync(Roles.CooperativeRepresentative);
        var nonOwnerRes = await nonOwnerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{materialInA.Id}/adjustments", validReq, JsonOptions);
        Assert.That(nonOwnerRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        // 4. Missing orchard -> 404 MemberOrchard.NotFound
        var missingOrchardId = Guid.NewGuid();
        var missingOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{missingOrchardId}/inventory-items/{materialInA.Id}/adjustments", validReq, JsonOptions);
        await AssertProblemAsync(missingOrchardRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(missingOrchardId).Code);

        // 5. Foreign orchard (Owner A calls Orchard B) -> 404 MemberOrchard.NotFound
        var foreignOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardBId}/inventory-items/{materialInA.Id}/adjustments", validReq, JsonOptions);
        await AssertProblemAsync(foreignOrchardRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(orchardBId).Code);

        // 6. Missing item -> 404 InventoryItem.NotFound
        var missingItemId = Guid.NewGuid();
        var missingItemRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{missingItemId}/adjustments", validReq, JsonOptions);
        await AssertProblemAsync(missingItemRes, HttpStatusCode.NotFound, InventoryItemErrors.NotFound(missingItemId).Code);

        // 7. Item of second orchard called via first orchard -> 404 InventoryItem.NotFound
        var crossItemReq = new RecordStockAdjustmentRequest(5m, StockAdjustmentReason.CountDifference, null, materialInB.RowVersion);
        var crossOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{materialInB.Id}/adjustments", crossItemReq, JsonOptions);
        await AssertProblemAsync(crossOrchardRes, HttpStatusCode.NotFound, InventoryItemErrors.NotFound(materialInB.Id).Code);

        // Verify state is completely unchanged
        var (reloadedA, _) = await ReloadAsync(materialInA.Id);
        var (reloadedB, _) = await ReloadAsync(materialInB.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedA.OnHandQuantity, Is.EqualTo(materialInA.OnHandQuantity));
            Assert.That(reloadedA.Movements, Is.Empty);
            Assert.That(reloadedB.OnHandQuantity, Is.EqualTo(materialInB.OnHandQuantity));
            Assert.That(reloadedB.Movements, Is.Empty);
        });
    }

    // =========================================================================
    // 9. EXTRA PROPERTIES DO NOT SPOOF ACTOR OR STATE (TC71-05)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_Security_ExtraPropertiesDoNotSpoofActorOrState()
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Anti Spoof Material");

        var spoofedUserId = Guid.NewGuid();
        var versionBase64 = Convert.ToBase64String(material.RowVersion);

        var spoofPayload = $$"""
        {
            "physicalQuantity": 15.5,
            "reason": "CountDifference",
            "note": "Anti-spoof payload",
            "rowVersion": "{{versionBase64}}",
            "actorId": "{{spoofedUserId}}",
            "userId": "{{spoofedUserId}}",
            "changedBy": "{{spoofedUserId}}",
            "onHandQuantity": 999,
            "weightedAverageCost": 1,
            "unitPrice": 1,
            "amount": 1,
            "movementDate": "2020-01-01T00:00:00Z",
            "countedAt": "2020-01-01T00:00:00Z",
            "sourceType": "PrivatePurchase"
        }
        """;

        using var content = new StringContent(spoofPayload, Encoding.UTF8, "application/json");
        var response = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == material.Id);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == material.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ChangedBy, Is.Not.EqualTo(spoofedUserId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));

            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(15.5m));
            Assert.That(reloaded.WeightedAverageCost, Is.Null);

            var movement = reloaded.Movements.Single();
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.StockCorrection));
            Assert.That(movement.MovementDate.Year, Is.Not.EqualTo(2020));
        });
    }

    // =========================================================================
    // 10. STATE RULES (TC71-06)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_State_ToolReturns400_RetiredReturns409_InactiveReferencesAllowed()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        // (a) Tool item -> 400 InvalidItemType
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "State Tool Item");
        var reqTool = new RecordStockAdjustmentRequest(5m, StockAdjustmentReason.CountDifference, null, tool.RowVersion);
        using var resTool = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/adjustments", reqTool, JsonOptions);
        await AssertProblemAsync(resTool, HttpStatusCode.BadRequest, InventoryItemErrors.InvalidItemType.Code);

        // (b) Retired material -> 409 ItemRetired
        var materialRetired = await CreateMaterialItemAsync(client, orchardId, unitId, "State Retired Material");
        await SeedStockAsync(materialRetired.Id, m => m.Retire());
        var dtoRetired = await GetItemAsync(client, orchardId, materialRetired.Id);
        var reqRetired = new RecordStockAdjustmentRequest(5m, StockAdjustmentReason.CountDifference, null, dtoRetired.RowVersion);
        using var resRetired = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{materialRetired.Id}/adjustments", reqRetired, JsonOptions);
        await AssertProblemAsync(resRetired, HttpStatusCode.Conflict, InventoryItemErrors.ItemRetired.Code);

        var (reloadedRetired, _) = await ReloadAsync(materialRetired.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedRetired.OnHandQuantity, Is.EqualTo(materialRetired.OnHandQuantity));
            Assert.That(reloadedRetired.Movements, Is.Empty);
        });

        // (c) Inactive orchard and retired unit -> 200 OK
        var materialActive = await CreateMaterialItemAsync(client, orchardId, unitId, "Active Material For Inactive Ref");
        using (var inactivateScope = _factory.Services.CreateScope())
        {
            var db = inactivateScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchardEntity = await db.MemberOrchards.SingleAsync(o => o.Id == orchardId);
            Assert.That(orchardEntity.Deactivate("Seasonal maintenance").IsSuccess, Is.True);
            var unitEntity = await db.Units.SingleAsync(u => u.Id == unitId);
            Assert.That(unitEntity.Retire().IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        var reqActive = new RecordStockAdjustmentRequest(5m, StockAdjustmentReason.CountDifference, null, materialActive.RowVersion);
        using var resActive = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{materialActive.Id}/adjustments", reqActive, JsonOptions);
        Assert.That(resActive.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (reloadedActive, _) = await ReloadAsync(materialActive.Id);
        Assert.That(reloadedActive.OnHandQuantity, Is.EqualTo(5m));
    }

    // =========================================================================
    // 11. ISOLATION (TC71-07)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_Isolation_PreservesHistoryAndCreatesNoExpense()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Isolation Material");

        await SeedStockAsync(material.Id, m =>
        {
            var r1 = m.RecordStockReceipt(10m, 50000m, SeedDate);
            if (r1.IsFailure)
            {
                return r1;
            }

            return m.ConsumeMaterial(3m, SeedDate);
        });

        var dto = await GetItemAsync(client, orchardId, material.Id);
        Assert.That(dto.OnHandQuantity, Is.EqualTo(7m));

        var request = new RecordStockAdjustmentRequest(8m, StockAdjustmentReason.CountDifference, null, dto.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == material.Id);
        var operationalExpensesCount = await db.OperationalExpenses.AsNoTracking().CountAsync(o => o.MemberOrchardId == orchardId);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Movements, Has.Count.EqualTo(3));
            var receipt = reloaded.Movements.Single(m => m.MovementType == MovementType.Receipt);
            var consumption = reloaded.Movements.Single(m => m.MovementType == MovementType.Consumption);
            var adjustment = reloaded.Movements.Single(m => m.MovementType == MovementType.Adjustment);

            Assert.That(receipt.Quantity, Is.EqualTo(10m));
            Assert.That(consumption.Quantity, Is.EqualTo(3m));
            Assert.That(adjustment.Quantity, Is.EqualTo(1m));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(8m));
            Assert.That(operationalExpensesCount, Is.EqualTo(0));
        });
    }

    // =========================================================================
    // 12. CONCURRENCY: STALE VERSION & REPLAY TOKEN (TC71-09)
    // =========================================================================

    [Test]
    public async Task RecordAdjustment_Concurrency_StaleAndReplayReturn409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Concurrency Material");

        // 1. Separate stale version (flip 1 byte)
        var staleVersion = (byte[])material.RowVersion.Clone();
        staleVersion[0] = (byte)(staleVersion[0] ^ 0xFF);

        var staleReq = new RecordStockAdjustmentRequest(12m, StockAdjustmentReason.CountDifference, null, staleVersion);
        using var staleResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", staleReq, JsonOptions);
        await AssertProblemAsync(staleResponse, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // 2. Successful first adjustment with original version
        var originalReq = new RecordStockAdjustmentRequest(12m, StockAdjustmentReason.CountDifference, null, material.RowVersion);
        using var firstResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", originalReq, JsonOptions);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Replay original token after success -> 409 ConcurrencyConflict
        using var replayResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", originalReq, JsonOptions);
        await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // Verify fresh DB
        var (reloaded, historyCount) = await ReloadAsync(material.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(12m));
            Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
            Assert.That(historyCount, Is.EqualTo(1));
        });
    }
}
