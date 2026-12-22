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
public class ToolStatusChangesIntegrationTests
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

    private async Task SeedStandardToolPoolsAsync(Guid toolId)
    {
        await SeedStockAsync(toolId, t =>
        {
            var r1 = t.RecordToolPurchase(10, 50000m, SeedDate);
            if (r1.IsFailure)
            {
                return r1;
            }

            var r2 = t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Damaged, 3, SeedDate);
            if (r2.IsFailure)
            {
                return r2;
            }

            var r3 = t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Lost, 2, SeedDate);
            if (r3.IsFailure)
            {
                return r3;
            }

            return t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Retired, 1, SeedDate);
        });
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

    private static decimal GetDtoPool(InventoryItemResponse dto, ToolStatusTransitionPool pool) => pool switch
    {
        ToolStatusTransitionPool.Available => dto.AvailableQuantity,
        ToolStatusTransitionPool.Damaged => dto.DamagedQuantity,
        ToolStatusTransitionPool.Lost => dto.LostQuantity,
        ToolStatusTransitionPool.Retired => dto.RetiredQuantity,
        _ => throw new ArgumentOutOfRangeException(nameof(pool), pool, "Unsupported tool status pool.")
    };

    // =========================================================================
    // 1. EACH ALLOWED PAIR (TC72-01)
    // =========================================================================

    [TestCase(ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged)]
    [TestCase(ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Lost)]
    [TestCase(ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Retired)]
    [TestCase(ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Available)]
    [TestCase(ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Retired)]
    [TestCase(ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Available)]
    [TestCase(ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Retired)]
    public async Task RecordToolStatusChange_EachAllowedPair_MovesPoolsAndRowVersionChanges(
        ToolStatusTransitionPool fromStatus,
        ToolStatusTransitionPool toStatus)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, $"Tool_{fromStatus}_{toStatus}");
        await SeedStandardToolPoolsAsync(tool.Id);

        var beforeDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(beforeDto.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(beforeDto.DamagedQuantity, Is.EqualTo(3m));
            Assert.That(beforeDto.LostQuantity, Is.EqualTo(2m));
            Assert.That(beforeDto.RetiredQuantity, Is.EqualTo(1m));
            Assert.That(beforeDto.ReservedQuantity, Is.EqualTo(0m));
        });

        var request = new RecordToolStatusChangeRequest(1, fromStatus, toStatus, null, beforeDto.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", request, JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentLength ?? 0, Is.EqualTo(0));
            Assert.That(response.Headers.Location, Is.Null, "Success must not return Location header.");
        });

        var afterDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(afterDto.RowVersion, Has.Length.EqualTo(8));
            Assert.That(afterDto.RowVersion, Is.Not.EqualTo(beforeDto.RowVersion), "RowVersion must change after status change.");
            Assert.That(afterDto.ReservedQuantity, Is.EqualTo(0m), "ReservedQuantity must not change.");

            Assert.That(GetDtoPool(afterDto, fromStatus), Is.EqualTo(GetDtoPool(beforeDto, fromStatus) - 1m));
            Assert.That(GetDtoPool(afterDto, toStatus), Is.EqualTo(GetDtoPool(beforeDto, toStatus) + 1m));

            foreach (var pool in Enum.GetValues<ToolStatusTransitionPool>())
            {
                if (pool != fromStatus && pool != toStatus)
                {
                    Assert.That(GetDtoPool(afterDto, pool), Is.EqualTo(GetDtoPool(beforeDto, pool)), $"Pool {pool} must remain unchanged.");
                }
            }
        });

        var (reloaded, historyCount) = await ReloadAsync(tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Movements.Count(m => m.MovementType == MovementType.ToolStatusChange), Is.EqualTo(4),
                "Exactly 3 seed + 1 new ToolStatusChange movements.");

            var newestMovement = reloaded.Movements
                .Where(m => m.MovementType == MovementType.ToolStatusChange)
                .MaxBy(m => m.MovementDate)!;

            Assert.That(newestMovement.Quantity, Is.EqualTo(1m));
            Assert.That(newestMovement.FromToolStatus, Is.EqualTo(Enum.Parse<ToolStatus>(fromStatus.ToString())));
            Assert.That(newestMovement.ToToolStatus, Is.EqualTo(Enum.Parse<ToolStatus>(toStatus.ToString())));
            Assert.That(newestMovement.SourceType, Is.EqualTo(MovementSourceType.StockCorrection));
            Assert.That(newestMovement.SourceReferenceId, Is.Null);
            Assert.That(newestMovement.Reason, Is.Null);
            Assert.That(newestMovement.UnitPrice, Is.Null);
            Assert.That(newestMovement.Amount, Is.Null);
            Assert.That(historyCount, Is.EqualTo(1));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.WeightedAverageCost, Is.Null);
        });
    }

    // =========================================================================
    // 2. MOVE ENTIRE POOL AND INSUFFICIENT SOURCE (TC72-02)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_MoveEntireSourcePool_Succeeds_AndInsufficientReturns400WithoutWriting()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Entire Source Pool Tool");
        await SeedStandardToolPoolsAsync(tool.Id);

        var beforeDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.That(beforeDto.LostQuantity, Is.EqualTo(2m));

        var url = $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes";

        // 1. Qty 3 (exceeds Lost pool of 2) -> 400 InsufficientSourcePool
        var reqExceed = new RecordToolStatusChangeRequest(
            3, ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Available, null, beforeDto.RowVersion);
        using var resExceed = await client.PostAsJsonAsync(url, reqExceed, JsonOptions);
        await AssertProblemAsync(resExceed, HttpStatusCode.BadRequest, InventoryItemErrors.InsufficientSourcePool.Code);

        // Verify reload: pools unchanged, history count unchanged
        var (reloadedBefore, historyCountBefore) = await ReloadAsync(tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedBefore.LostQuantity, Is.EqualTo(2m));
            Assert.That(reloadedBefore.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(historyCountBefore, Is.EqualTo(0));
        });

        // Check GET rowVersion unchanged
        var checkDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.That(checkDto.RowVersion, Is.EqualTo(beforeDto.RowVersion));

        // 2. Qty 2 (exact Lost pool, using original rowVersion since previous call did not write) -> 200 OK
        var reqExact = new RecordToolStatusChangeRequest(
            2, ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Available, null, beforeDto.RowVersion);
        using var resExact = await client.PostAsJsonAsync(url, reqExact, JsonOptions);
        Assert.That(resExact.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify reload: Lost becomes 0, Available becomes 6
        var (reloadedAfter, historyCountAfter) = await ReloadAsync(tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedAfter.LostQuantity, Is.EqualTo(0m));
            Assert.That(reloadedAfter.AvailableQuantity, Is.EqualTo(6m));
            Assert.That(historyCountAfter, Is.EqualTo(1));
        });

        var afterDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.That(afterDto.LostQuantity, Is.EqualTo(0m));
        Assert.That(afterDto.AvailableQuantity, Is.EqualTo(6m));
        Assert.That(afterDto.RowVersion, Is.Not.EqualTo(beforeDto.RowVersion));
    }

    // =========================================================================
    // 3. INVALID TRANSITIONS (TC72-03)
    // =========================================================================

    [TestCase(ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Lost)]
    [TestCase(ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Damaged)]
    [TestCase(ToolStatusTransitionPool.Retired, ToolStatusTransitionPool.Available)]
    [TestCase(ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Available)]
    public async Task RecordToolStatusChange_InvalidTransition_Returns400WithoutWriting(
        ToolStatusTransitionPool fromStatus,
        ToolStatusTransitionPool toStatus)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, $"InvalidTrans_{fromStatus}_{toStatus}");
        await SeedStandardToolPoolsAsync(tool.Id);

        var beforeDto = await GetItemAsync(client, orchardId, tool.Id);

        var request = new RecordToolStatusChangeRequest(1, fromStatus, toStatus, null, beforeDto.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.InvalidTransition.Code);

        var (reloaded, historyCount) = await ReloadAsync(tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(reloaded.DamagedQuantity, Is.EqualTo(3m));
            Assert.That(reloaded.LostQuantity, Is.EqualTo(2m));
            Assert.That(reloaded.RetiredQuantity, Is.EqualTo(1m));
            Assert.That(historyCount, Is.EqualTo(0));
        });

        var afterDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.That(afterDto.RowVersion, Is.EqualTo(beforeDto.RowVersion));
    }

    // =========================================================================
    // 4. FIELD VALIDATION CODES (TC72-04, TC72-05, TC72-06)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_Validation_ReturnsFieldCodes()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Validation Fields Tool");

        var url = $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes";
        var validRowVersionBase64 = Convert.ToBase64String(tool.RowVersion);

        // 1. quantity: 0 -> OutOfRange
        var reqZeroQty = new RecordToolStatusChangeRequest(
            0, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, tool.RowVersion);
        using var resZeroQty = await client.PostAsJsonAsync(url, reqZeroQty, JsonOptions);
        await AssertValidationErrorAsync(resZeroQty, "quantity", InventoryItemValidationCodes.QuantityOutOfRange);

        // 2. quantity: -1 -> OutOfRange
        var reqNegQty = new RecordToolStatusChangeRequest(
            -1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, tool.RowVersion);
        using var resNegQty = await client.PostAsJsonAsync(url, reqNegQty, JsonOptions);
        await AssertValidationErrorAsync(resNegQty, "quantity", InventoryItemValidationCodes.QuantityOutOfRange);

        // 3. Missing quantity (raw JSON) -> Quantity.Required
        using var missingQtyContent = new StringContent(
            $$"""{"fromStatus":"Available","toStatus":"Damaged","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resMissingQty = await client.PostAsync(url, missingQtyContent);
        await AssertValidationErrorAsync(resMissingQty, "quantity", InventoryItemValidationCodes.QuantityRequired);

        // 4. Missing fromStatus (raw JSON) -> FromStatus.Required
        using var missingFromContent = new StringContent(
            $$"""{"quantity":1,"toStatus":"Damaged","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resMissingFrom = await client.PostAsync(url, missingFromContent);
        await AssertValidationErrorAsync(resMissingFrom, "fromStatus", InventoryItemValidationCodes.FromStatusRequired);

        // 5. Missing toStatus (raw JSON) -> ToStatus.Required
        using var missingToContent = new StringContent(
            $$"""{"quantity":1,"fromStatus":"Available","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resMissingTo = await client.PostAsync(url, missingToContent);
        await AssertValidationErrorAsync(resMissingTo, "toStatus", InventoryItemValidationCodes.ToStatusRequired);

        // 6. fromStatus: 0 (numeric) -> FromStatus.InvalidValue
        using var zeroFromContent = new StringContent(
            $$"""{"quantity":1,"fromStatus":0,"toStatus":"Damaged","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resZeroFrom = await client.PostAsync(url, zeroFromContent);
        await AssertValidationErrorAsync(resZeroFrom, "fromStatus", InventoryItemValidationCodes.FromStatusInvalidValue);

        // 7. toStatus: 9 (numeric) -> ToStatus.InvalidValue
        using var nineToContent = new StringContent(
            $$"""{"quantity":1,"fromStatus":"Available","toStatus":9,"note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resNineTo = await client.PostAsync(url, nineToContent);
        await AssertValidationErrorAsync(resNineTo, "toStatus", InventoryItemValidationCodes.ToStatusInvalidValue);

        // 8. note: 501 chars -> Note.TooLong
        var longNote = new string('A', 501);
        var reqLongNote = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, longNote, tool.RowVersion);
        using var resLongNote = await client.PostAsJsonAsync(url, reqLongNote, JsonOptions);
        await AssertValidationErrorAsync(resLongNote, "note", InventoryItemValidationCodes.NoteTooLong);

        // 9. rowVersion: 7 bytes -> RowVersion.InvalidFormat
        var reqShortRowVersion = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, [1, 2, 3, 4, 5, 6, 7]);
        using var resShortVer = await client.PostAsJsonAsync(url, reqShortRowVersion, JsonOptions);
        await AssertValidationErrorAsync(resShortVer, "rowVersion", InventoryItemValidationCodes.RowVersionInvalidFormat);

        // 10. Missing rowVersion (raw JSON) -> RowVersion.Required
        using var missingRowVersionContent = new StringContent(
            $$"""{"quantity":1,"fromStatus":"Available","toStatus":"Damaged","note":null}""",
            Encoding.UTF8, "application/json");
        using var resMissingVer = await client.PostAsync(url, missingRowVersionContent);
        await AssertValidationErrorAsync(resMissingVer, "rowVersion", InventoryItemValidationCodes.RowVersionRequired);
    }

    // =========================================================================
    // 5. BINDING VALIDATION (TC72-04, TC72-05)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_Binding_RejectsDecimalStringAndOutOfContractEnum()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Binding Tool");

        var url = $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes";
        var validRowVersionBase64 = Convert.ToBase64String(tool.RowVersion);

        // 1. quantity: 1.5
        using var decimalQtyContent = new StringContent(
            $$"""{"quantity":1.5,"fromStatus":"Available","toStatus":"Damaged","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resDecQty = await client.PostAsync(url, decimalQtyContent);
        await AssertValidationErrorAsync(resDecQty, "quantity", ApiErrorCodes.InvalidInputType);

        // 2. quantity: "2" (string)
        using var stringQtyContent = new StringContent(
            $$"""{"quantity":"2","fromStatus":"Available","toStatus":"Damaged","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resStrQty = await client.PostAsync(url, stringQtyContent);
        await AssertValidationErrorAsync(resStrQty, "quantity", ApiErrorCodes.InvalidInputType);

        // 3. quantity: 3000000000 (exceeds int.MaxValue)
        using var overflowQtyContent = new StringContent(
            $$"""{"quantity":3000000000,"fromStatus":"Available","toStatus":"Damaged","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resOverflowQty = await client.PostAsync(url, overflowQtyContent);
        await AssertValidationErrorAsync(resOverflowQty, "quantity", ApiErrorCodes.InvalidInputType);

        // 4. fromStatus: "Reserved"
        using var reservedFromContent = new StringContent(
            $$"""{"quantity":1,"fromStatus":"Reserved","toStatus":"Damaged","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resReservedFrom = await client.PostAsync(url, reservedFromContent);
        await AssertValidationErrorAsync(resReservedFrom, "fromStatus", ApiErrorCodes.InvalidInputType);

        // 5. toStatus: "InUse"
        using var inUseToContent = new StringContent(
            $$"""{"quantity":1,"fromStatus":"Available","toStatus":"InUse","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resInUseTo = await client.PostAsync(url, inUseToContent);
        await AssertValidationErrorAsync(resInUseTo, "toStatus", ApiErrorCodes.InvalidInputType);

        // 6. fromStatus: "Repaired"
        using var repairedFromContent = new StringContent(
            $$"""{"quantity":1,"fromStatus":"Repaired","toStatus":"Available","note":null,"rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        using var resRepairedFrom = await client.PostAsync(url, repairedFromContent);
        await AssertValidationErrorAsync(resRepairedFrom, "fromStatus", ApiErrorCodes.InvalidInputType);

        // Verify fresh reload unchanged
        var (reloaded, historyCount) = await ReloadAsync(tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Movements, Is.Empty);
            Assert.That(historyCount, Is.EqualTo(0));
        });
    }

    // =========================================================================
    // 6. NOTE TRIMMED AND WHITESPACE (TC72-06)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_Note_TrimmedAndWhitespaceStoredAsNull()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Note Tool");
        await SeedStandardToolPoolsAsync(tool.Id);

        var url = $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes";

        // 1. Note "  found in shed  " -> movement Note "found in shed"
        var dto1 = await GetItemAsync(client, orchardId, tool.Id);
        var req1 = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, "  found in shed  ", dto1.RowVersion);
        using var res1 = await client.PostAsJsonAsync(url, req1, JsonOptions);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 2. Note "   " -> movement Note null
        var dto2 = await GetItemAsync(client, orchardId, tool.Id);
        var req2 = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, "   ", dto2.RowVersion);
        using var res2 = await client.PostAsJsonAsync(url, req2, JsonOptions);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Note exactly 500 characters -> 200 OK
        var dto3 = await GetItemAsync(client, orchardId, tool.Id);
        var exact500Note = new string('B', 500);
        var req3 = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, exact500Note, dto3.RowVersion);
        using var res3 = await client.PostAsJsonAsync(url, req3, JsonOptions);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (reloaded, _) = await ReloadAsync(tool.Id);
        var statusMovements = reloaded.Movements
            .Where(m => m.MovementType == MovementType.ToolStatusChange)
            .OrderBy(m => m.MovementDate)
            .ToList();

        // 3 seed + 3 new = 6 status change movements
        Assert.That(statusMovements, Has.Count.EqualTo(6));
        var newMovements = statusMovements.Skip(3).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(newMovements[0].Note, Is.EqualTo("found in shed"));
            Assert.That(newMovements[1].Note, Is.Null);
            Assert.That(newMovements[2].Note, Is.EqualTo(exact500Note));
        });
    }

    // =========================================================================
    // 7. SECURITY: AUTHENTICATION AND AUTHORIZATION (TC72-07)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_Security_AuthenticationAndAuthorization()
    {
        var (client, orchardAId, _, _) = await SetupOwnerAsync();
        var (clientB, orchardBId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var toolInA = await CreateToolItemAsync(client, orchardAId, unitId, "Security Tool A");
        var toolInB = await CreateToolItemAsync(clientB, orchardBId, unitId, "Security Tool B");
        await SeedStandardToolPoolsAsync(toolInA.Id);
        await SeedStandardToolPoolsAsync(toolInB.Id);

        var freshDtoA = await GetItemAsync(client, orchardAId, toolInA.Id);
        var freshDtoB = await GetItemAsync(clientB, orchardBId, toolInB.Id);

        var validReq = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, freshDtoA.RowVersion);

        // 1. Anonymous -> 401
        using var anonClient = _factory.CreateClient();
        using var anonRes = await anonClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{toolInA.Id}/tool-status-changes", validReq, JsonOptions);
        await AssertProblemAsync(anonRes, HttpStatusCode.Unauthorized, ApiErrorCodes.Unauthorized);

        // 2. Non-owner role (CooperativeRepresentative) -> 403
        var (nonOwnerClient, _, _, _) = await SetupOwnerAsync(Roles.CooperativeRepresentative);
        using var nonOwnerRes = await nonOwnerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{toolInA.Id}/tool-status-changes", validReq, JsonOptions);
        await AssertProblemAsync(nonOwnerRes, HttpStatusCode.Forbidden, ApiErrorCodes.Forbidden);

        // 3. Foreign orchard (Owner A calls Orchard B) -> 404 MemberOrchard.NotFound
        using var foreignOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardBId}/inventory-items/{toolInA.Id}/tool-status-changes", validReq, JsonOptions);
        await AssertProblemAsync(foreignOrchardRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(orchardBId).Code);

        // 4. Missing orchard -> 404 MemberOrchard.NotFound
        var missingOrchardId = Guid.NewGuid();
        using var missingOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{missingOrchardId}/inventory-items/{toolInA.Id}/tool-status-changes", validReq, JsonOptions);
        await AssertProblemAsync(missingOrchardRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(missingOrchardId).Code);

        // 5. Missing item -> 404 InventoryItem.NotFound
        var missingItemId = Guid.NewGuid();
        using var missingItemRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{missingItemId}/tool-status-changes", validReq, JsonOptions);
        await AssertProblemAsync(missingItemRes, HttpStatusCode.NotFound, InventoryItemErrors.NotFound(missingItemId).Code);

        // 6. Item of second orchard called via first orchard -> 404 InventoryItem.NotFound
        var crossItemReq = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, freshDtoB.RowVersion);
        using var crossOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{toolInB.Id}/tool-status-changes", crossItemReq, JsonOptions);
        await AssertProblemAsync(crossOrchardRes, HttpStatusCode.NotFound, InventoryItemErrors.NotFound(toolInB.Id).Code);

        // Verify reload unchanged
        var (reloadedA, historyCountA) = await ReloadAsync(toolInA.Id);
        var (reloadedB, historyCountB) = await ReloadAsync(toolInB.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedA.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(reloadedA.DamagedQuantity, Is.EqualTo(3m));
            Assert.That(historyCountA, Is.EqualTo(0));

            Assert.That(reloadedB.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(reloadedB.DamagedQuantity, Is.EqualTo(3m));
            Assert.That(historyCountB, Is.EqualTo(0));
        });
    }

    // =========================================================================
    // 8. SECURITY: EXTRA PROPERTIES DO NOT SPOOF (TC72-07)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_Security_ExtraPropertiesDoNotSpoofActorOrState()
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Anti Spoof Tool");
        await SeedStandardToolPoolsAsync(tool.Id);

        var freshDto = await GetItemAsync(client, orchardId, tool.Id);
        var spoofedUserId = Guid.NewGuid();
        var versionBase64 = Convert.ToBase64String(freshDto.RowVersion);

        var spoofPayload = $$"""
        {
            "quantity": 1,
            "fromStatus": "Available",
            "toStatus": "Damaged",
            "note": "Anti-spoof payload",
            "rowVersion": "{{versionBase64}}",
            "actorId": "{{spoofedUserId}}",
            "userId": "{{spoofedUserId}}",
            "changedBy": "{{spoofedUserId}}",
            "availableQuantity": 999,
            "damagedQuantity": 999,
            "occurredAt": "2020-01-01T00:00:00Z",
            "movementDate": "2020-01-01T00:00:00Z"
        }
        """;

        using var content = new StringContent(spoofPayload, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == tool.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ChangedBy, Is.Not.EqualTo(spoofedUserId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));

            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(3m), "Available must be 4 - 1 = 3.");
            Assert.That(reloaded.DamagedQuantity, Is.EqualTo(4m), "Damaged must be 3 + 1 = 4.");

            var newestMovement = reloaded.Movements
                .Where(m => m.MovementType == MovementType.ToolStatusChange)
                .MaxBy(m => m.MovementDate)!;
            Assert.That(newestMovement.MovementDate.Year, Is.Not.EqualTo(2020));
        });
    }

    // =========================================================================
    // 9. STATE RULES (TC72-08)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_State_MaterialReturns400_RetiredReturns409_InactiveReferencesAllowed()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        // (a) Material item -> 400 InvalidItemType
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "State Material Item");
        var reqMaterial = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, material.RowVersion);
        using var resMaterial = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/tool-status-changes", reqMaterial, JsonOptions);
        await AssertProblemAsync(resMaterial, HttpStatusCode.BadRequest, InventoryItemErrors.InvalidItemType.Code);

        // (b) Tool retired -> 409 ItemRetired
        var toolRetired = await CreateToolItemAsync(client, orchardId, unitId, "State Retired Tool");
        await SeedStockAsync(toolRetired.Id, t =>
        {
            var r1 = t.RecordToolPurchase(5, 1000m, SeedDate);
            if (r1.IsFailure)
            {
                return r1;
            }
            return t.Retire();
        });
        var dtoRetired = await GetItemAsync(client, orchardId, toolRetired.Id);
        var reqRetired = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, dtoRetired.RowVersion);
        using var resRetired = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{toolRetired.Id}/tool-status-changes", reqRetired, JsonOptions);
        await AssertProblemAsync(resRetired, HttpStatusCode.Conflict, InventoryItemErrors.ItemRetired.Code);

        var (reloadedRetired, historyCountRetired) = await ReloadAsync(toolRetired.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedRetired.AvailableQuantity, Is.EqualTo(5m));
            Assert.That(reloadedRetired.Movements.Count(m => m.MovementType == MovementType.ToolStatusChange), Is.EqualTo(0));
            Assert.That(historyCountRetired, Is.EqualTo(0));
        });

        // (c) Inactive orchard and retired unit -> 200 OK
        var toolActive = await CreateToolItemAsync(client, orchardId, unitId, "Active Tool For Inactive Ref");
        await SeedStockAsync(toolActive.Id, t => t.RecordToolPurchase(5, 1000m, SeedDate));
        var dtoActive = await GetItemAsync(client, orchardId, toolActive.Id);

        using (var inactivateScope = _factory.Services.CreateScope())
        {
            var db = inactivateScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchardEntity = await db.MemberOrchards.SingleAsync(o => o.Id == orchardId);
            Assert.That(orchardEntity.Deactivate("Seasonal maintenance").IsSuccess, Is.True);
            var unitEntity = await db.Units.SingleAsync(u => u.Id == unitId);
            Assert.That(unitEntity.Retire().IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        var reqActive = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, dtoActive.RowVersion);
        using var resActive = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{toolActive.Id}/tool-status-changes", reqActive, JsonOptions);
        Assert.That(resActive.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (reloadedActive, _) = await ReloadAsync(toolActive.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedActive.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(reloadedActive.DamagedQuantity, Is.EqualTo(1m));
        });
    }

    // =========================================================================
    // 10. ALL UNITS TO RETIRED POOL KEEPS ITEM ACTIVE (TC72-08)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_AllUnitsToRetiredPool_ItemStaysActive()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "All To Retired Pool Tool");

        await SeedStockAsync(tool.Id, t => t.RecordToolPurchase(2, 5000m, SeedDate));
        var beforeDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(beforeDto.AvailableQuantity, Is.EqualTo(2m));
            Assert.That(beforeDto.Status, Is.EqualTo(InventoryItemStatus.Active));
        });

        var request = new RecordToolStatusChangeRequest(
            2, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Retired, null, beforeDto.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var afterDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(afterDto.Status, Is.EqualTo(InventoryItemStatus.Active), "Item lifecycle status must stay Active.");
            Assert.That(afterDto.RetiredQuantity, Is.EqualTo(2m));
            Assert.That(afterDto.AvailableQuantity, Is.EqualTo(0m));
        });
    }

    // =========================================================================
    // 11. ISOLATION: RESERVED, PREEXISTING MOVEMENTS, NO EXPENSE (TC72-14)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_Isolation_PreservesHistoryReservedAndCreatesNoExpense()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Isolation Tool");

        await SeedStockAsync(tool.Id, t =>
        {
            var r1 = t.RecordToolPurchase(10, 50000m, SeedDate);
            if (r1.IsFailure)
            {
                return r1;
            }
            var r2 = t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Reserved, 2, SeedDate);
            if (r2.IsFailure)
            {
                return r2;
            }
            return t.UpdateToolStatus(ToolStatus.Available, ToolStatus.Damaged, 1, SeedDate);
        });

        var beforeDto = await GetItemAsync(client, orchardId, tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(beforeDto.AvailableQuantity, Is.EqualTo(7m));
            Assert.That(beforeDto.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(beforeDto.DamagedQuantity, Is.EqualTo(1m));
        });

        List<InventoryMovement> movementsBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            movementsBefore = await db.InventoryMovements.AsNoTracking()
                .Where(m => m.InventoryItemId == tool.Id)
                .OrderBy(m => m.MovementDate)
                .ToListAsync();
        }
        Assert.That(movementsBefore, Has.Count.EqualTo(3));

        var request = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, beforeDto.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var operationalExpensesCount = await verifyDb.OperationalExpenses.AsNoTracking().CountAsync(o => o.MemberOrchardId == orchardId);

        Assert.Multiple(() =>
        {
            Assert.That(operationalExpensesCount, Is.EqualTo(0), "No OperationalExpense should be created.");
            Assert.That(reloaded.ReservedQuantity, Is.EqualTo(2m), "ReservedQuantity must stay 2m.");
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(6m));
            Assert.That(reloaded.DamagedQuantity, Is.EqualTo(2m));
            Assert.That(reloaded.Movements, Has.Count.EqualTo(4));

            foreach (var oldMv in movementsBefore)
            {
                var matched = reloaded.Movements.SingleOrDefault(m => m.Id == oldMv.Id);
                Assert.That(matched, Is.Not.Null);
                Assert.That(matched!.Quantity, Is.EqualTo(oldMv.Quantity));
                Assert.That(matched.MovementType, Is.EqualTo(oldMv.MovementType));
                Assert.That(matched.FromToolStatus, Is.EqualTo(oldMv.FromToolStatus));
                Assert.That(matched.ToToolStatus, Is.EqualTo(oldMv.ToToolStatus));
            }
        });
    }

    // =========================================================================
    // 12. CONCURRENCY: STALE VERSION AND REPLAY (TC72-09)
    // =========================================================================

    [Test]
    public async Task RecordToolStatusChange_Concurrency_StaleAndReplayReturn409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Concurrency Tool");
        await SeedStockAsync(tool.Id, t => t.RecordToolPurchase(10, 50000m, SeedDate));

        var freshDto = await GetItemAsync(client, orchardId, tool.Id);

        // 1. Stale row version (flip 1 byte)
        var staleVersion = (byte[])freshDto.RowVersion.Clone();
        staleVersion[0] = (byte)(staleVersion[0] ^ 0xFF);

        var staleReq = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, staleVersion);
        using var staleResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", staleReq, JsonOptions);
        await AssertProblemAsync(staleResponse, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // 2. Successful first change with original row version
        var originalReq = new RecordToolStatusChangeRequest(
            1, ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged, null, freshDto.RowVersion);
        using var firstResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", originalReq, JsonOptions);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Replay original row version after success -> 409 ConcurrencyConflict
        using var replayResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-status-changes", originalReq, JsonOptions);
        await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // Verify fresh DB
        var (reloaded, historyCount) = await ReloadAsync(tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(9m));
            Assert.That(reloaded.DamagedQuantity, Is.EqualTo(1m));
            Assert.That(reloaded.Movements.Count(m => m.MovementType == MovementType.ToolStatusChange), Is.EqualTo(1));
            Assert.That(historyCount, Is.EqualTo(1));
        });
    }
}
