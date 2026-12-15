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
public class ToolPurchasesIntegrationTests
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

    private static async Task<InventoryItemResponse> CreateToolItemAsync(
        HttpClient client, Guid orchardId, Guid unitId, string name = "Test Pruning Tool")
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
    // 1. BASIC SUCCESS CASES (TC70-01)
    // =========================================================================

    [TestCase(1, 0)]
    [TestCase(5, 100000)]
    public async Task RecordToolPurchase_Success_SingleAndMultipleQuantity_ZeroAndPositiveAmount(int quantity, decimal amount)
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, $"Tool Qty{quantity} Amt{amount}");

        var purchasedAt = Clock.GetUtcNow().AddMinutes(-10);
        var note = "   Pruning shear purchase note   ";
        var request = new RecordToolPurchaseRequest(
            purchasedAt,
            quantity,
            amount,
            note,
            tool.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentLength ?? 0, Is.EqualTo(0));
            Assert.That(response.Headers.Location, Is.Null, "Success must not return Location header.");
        });

        // Verify GET endpoint returns new 8-byte rowVersion different from old token
        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var updatedDto = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(updatedDto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(updatedDto!.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity + quantity));
            Assert.That(updatedDto.RowVersion, Has.Length.EqualTo(8));
            Assert.That(updatedDto.RowVersion, Is.Not.EqualTo(tool.RowVersion), "GET rowVersion must differ from old token.");
        });

        // Fresh DbContext AsNoTracking reload item + movements + ChangeHistory
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == tool.Id && h.Action == "Update");
        var operationalExpensesCount = await db.OperationalExpenses.AsNoTracking().CountAsync(o => o.MemberOrchardId == orchardId);

        Assert.Multiple(() =>
        {
            // RowVersion matches fresh DB
            Assert.That(reloaded.RowVersion, Is.EqualTo(updatedDto!.RowVersion));

            // Only Available increases; OnHand/WAC/all other 4 pools unchanged
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity + quantity));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.WeightedAverageCost, Is.Null);
            Assert.That(reloaded.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.LostQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.RetiredQuantity, Is.EqualTo(0m));

            // No OperationalExpense created
            Assert.That(operationalExpensesCount, Is.EqualTo(0));

            // Exactly 1 new ToolPurchase movement
            Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
            var movement = reloaded.Movements.Single();

            Assert.That(movement.MovementType, Is.EqualTo(MovementType.ToolPurchase));
            Assert.That(movement.MovementDate, Is.EqualTo(purchasedAt.ToUniversalTime()));
            Assert.That(movement.Quantity, Is.EqualTo(quantity));
            Assert.That(movement.PackageQuantity, Is.Null);
            Assert.That(movement.FromToolStatus, Is.Null);
            Assert.That(movement.ToToolStatus, Is.Null);
            Assert.That(movement.Reason, Is.Null);
            Assert.That(movement.SourceReferenceId, Is.Null);
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.PrivatePurchase));
            Assert.That(movement.Note, Is.EqualTo("Pruning shear purchase note"));
            Assert.That(movement.Amount, Is.EqualTo(amount));
            Assert.That(movement.UnitPrice, Is.Not.Null);
            Assert.That(movement.UnitPrice!.Value, Is.GreaterThanOrEqualTo(0m));

            // Exactly 1 Update audit history
            Assert.That(history.EntityType, Is.EqualTo(nameof(InventoryItem)));
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedFields, Does.Contain(nameof(InventoryItem.AvailableQuantity)));
            Assert.That(history.ChangedAt, Is.Not.EqualTo(purchasedAt));

            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.GetProperty(nameof(InventoryItem.AvailableQuantity)).GetDecimal(), Is.EqualTo(tool.AvailableQuantity));

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty(nameof(InventoryItem.AvailableQuantity)).GetDecimal(), Is.EqualTo(tool.AvailableQuantity + quantity));
            Assert.That(newDoc.RootElement.GetProperty("ToolPurchaseMovementId").GetGuid(), Is.EqualTo(movement.Id));
            Assert.That(newDoc.RootElement.GetProperty("Quantity").GetInt32(), Is.EqualTo(quantity));
            Assert.That(newDoc.RootElement.GetProperty("Amount").GetDecimal(), Is.EqualTo(amount));
            Assert.That(newDoc.RootElement.GetProperty("PurchasedAt").GetDateTimeOffset(), Is.EqualTo(purchasedAt.ToUniversalTime()));
            Assert.That(newDoc.RootElement.GetProperty("SourceType").GetString(), Is.EqualTo(nameof(MovementSourceType.PrivatePurchase)));
        });
    }

    // =========================================================================
    // 2. SQL MONEY PRESERVATION AND BOUNDARIES (TC70-03)
    // =========================================================================

    private static readonly object[] MoneyTestCases =
    [
        new object[] { 3, 100000m },
        new object[] { 200, 0.01m },
        new object[] { int.MaxValue, 0.01m },
        new object[] { 100, 9999999999999999.99m },
        new object[] { 1, 0m }
    ];

    [TestCaseSource(nameof(MoneyTestCases))]
    public async Task RecordToolPurchase_MoneyPreservation_SqlReloadMatchesCanonicalAmount(int quantity, decimal amount)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, $"Money Tool Qty{quantity}");

        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-1),
            quantity,
            amount,
            "Money test note",
            tool.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);

        Assert.Multiple(() =>
        {
            var movement = reloaded.Movements.Single();
            Assert.That(movement.Amount, Is.EqualTo(amount), "Canonical Amount must be EXACT after SQL reload.");
            Assert.That(movement.UnitPrice, Is.Not.Null, "UnitPrice must be non-null representable.");
            Assert.That(movement.UnitPrice!.Value, Is.GreaterThanOrEqualTo(0m), "UnitPrice must be non-negative.");
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity + quantity));
        });
    }

    [Test]
    public async Task RecordToolPurchase_AmountMaxWithQty1_Returns400ToolPurchaseValueOutOfRange()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Max Price Overflow Tool");

        // Amount max with qty 1 -> rawUnitPrice exceeds decimal(18, 4) max -> 400 ToolPurchaseValueOutOfRange
        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-1),
            1,
            9999999999999999.99m,
            "Overflow raw unit price note",
            tool.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.ToolPurchaseValueOutOfRange.Code);

        // Verify state is completely unchanged
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var auditCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == tool.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.RowVersion, Is.EqualTo(tool.RowVersion));
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity));
            Assert.That(reloaded.Movements, Is.Empty);
            Assert.That(auditCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RecordToolPurchase_PoolAdditionExceedsStorage_Returns400ToolPurchaseValueOutOfRange()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Near Max Pool Tool");

        // Seed near-max pool using EF Entry
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbItem = await seedDb.InventoryItems.SingleAsync(i => i.Id == tool.Id);
            seedDb.Entry(dbItem).Property(x => x.AvailableQuantity).CurrentValue = 99_999_999_999_999.0000m;
            await seedDb.SaveChangesAsync();
        }

        // Get fresh token
        using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}");
        var toolNearMax = await getResp.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(toolNearMax, Is.Not.Null);

        // Attempt purchase of 1 -> 99_999_999_999_999 + 1 = 100_000_000_000_000 > decimal(18,4) max
        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-1),
            1,
            100m,
            "Pool overflow attempt",
            toolNearMax!.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.ToolPurchaseValueOutOfRange.Code);

        // Verify state is completely unchanged
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var auditCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == tool.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.RowVersion, Is.EqualTo(toolNearMax.RowVersion));
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(99_999_999_999_999.0000m));
            Assert.That(reloaded.Movements, Is.Empty);
            Assert.That(auditCount, Is.EqualTo(1));
        });
    }

    // =========================================================================
    // 3. VALIDATION AND MODEL BINDING (TC70-02)
    // =========================================================================

    [Test]
    public async Task RecordToolPurchase_Validation_RequiredNullOrEmptyFields_ReturnsValidationErrors()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Validation Required Tool");

        // Missing purchasedAt
        var reqNoDate = new RecordToolPurchaseRequest(null, 5, 50000m, "Note", tool.RowVersion);
        using var resNoDate = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", reqNoDate, JsonOptions);
        await AssertValidationErrorAsync(resNoDate, "purchasedAt", InventoryItemValidationCodes.PurchasedAtRequired);

        // Missing quantity
        var reqNoQty = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddMinutes(-1), null, 50000m, "Note", tool.RowVersion);
        using var resNoQty = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", reqNoQty, JsonOptions);
        await AssertValidationErrorAsync(resNoQty, "quantity", InventoryItemValidationCodes.QuantityRequired);

        // Missing amount
        var reqNoAmt = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddMinutes(-1), 5, null, "Note", tool.RowVersion);
        using var resNoAmt = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", reqNoAmt, JsonOptions);
        await AssertValidationErrorAsync(resNoAmt, "amount", InventoryItemValidationCodes.AmountRequired);

        // Missing rowVersion
        var reqNoVer = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddMinutes(-1), 5, 50000m, "Note", []);
        using var resNoVer = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", reqNoVer, JsonOptions);
        await AssertValidationErrorAsync(resNoVer, "rowVersion", InventoryItemValidationCodes.RowVersionRequired);
    }

    [Test]
    public async Task RecordToolPurchase_Validation_RealJsonOmissionAndExplicitNull_ReturnsValidationErrors()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Omission Validation Tool");

        var validRowVersionBase64 = Convert.ToBase64String(tool.RowVersion);
        var validPurchasedAtIso = Clock.GetUtcNow().AddMinutes(-1).ToString("O");
        const int validQuantity = 5;
        const decimal validAmount = 50000m;
        const string validNote = "Valid payload note";

        var url = $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases";

        Dictionary<string, object?> CreateValidDictionary() => new()
        {
            ["purchasedAt"] = validPurchasedAtIso,
            ["quantity"] = validQuantity,
            ["amount"] = validAmount,
            ["note"] = validNote,
            ["rowVersion"] = validRowVersionBase64
        };

        // 1. purchasedAt omitted
        var dictNoDate = CreateValidDictionary();
        dictNoDate.Remove("purchasedAt");
        using var resNoDate = await client.PostAsJsonAsync(url, dictNoDate);
        await AssertValidationErrorAsync(resNoDate, "purchasedAt", InventoryItemValidationCodes.PurchasedAtRequired);

        // 2. purchasedAt explicit null
        var dictNullDate = CreateValidDictionary();
        dictNullDate["purchasedAt"] = null;
        using var resNullDate = await client.PostAsJsonAsync(url, dictNullDate);
        await AssertValidationErrorAsync(resNullDate, "purchasedAt", InventoryItemValidationCodes.PurchasedAtRequired);

        // 3. quantity omitted
        var dictNoQty = CreateValidDictionary();
        dictNoQty.Remove("quantity");
        using var resNoQty = await client.PostAsJsonAsync(url, dictNoQty);
        await AssertValidationErrorAsync(resNoQty, "quantity", InventoryItemValidationCodes.QuantityRequired);

        // 4. quantity explicit null
        var dictNullQty = CreateValidDictionary();
        dictNullQty["quantity"] = null;
        using var resNullQty = await client.PostAsJsonAsync(url, dictNullQty);
        await AssertValidationErrorAsync(resNullQty, "quantity", InventoryItemValidationCodes.QuantityRequired);

        // 5. amount omitted
        var dictNoAmt = CreateValidDictionary();
        dictNoAmt.Remove("amount");
        using var resNoAmt = await client.PostAsJsonAsync(url, dictNoAmt);
        await AssertValidationErrorAsync(resNoAmt, "amount", InventoryItemValidationCodes.AmountRequired);

        // 6. amount explicit null
        var dictNullAmt = CreateValidDictionary();
        dictNullAmt["amount"] = null;
        using var resNullAmt = await client.PostAsJsonAsync(url, dictNullAmt);
        await AssertValidationErrorAsync(resNullAmt, "amount", InventoryItemValidationCodes.AmountRequired);

        // 7. rowVersion omitted
        var dictNoVer = CreateValidDictionary();
        dictNoVer.Remove("rowVersion");
        using var resNoVer = await client.PostAsJsonAsync(url, dictNoVer);
        await AssertValidationErrorAsync(resNoVer, "rowVersion", InventoryItemValidationCodes.RowVersionRequired);

        // 8. rowVersion explicit null
        var dictNullVer = CreateValidDictionary();
        dictNullVer["rowVersion"] = null;
        using var resNullVer = await client.PostAsJsonAsync(url, dictNullVer);
        await AssertValidationErrorAsync(resNullVer, "rowVersion", InventoryItemValidationCodes.RowVersionRequired);

        // Assert fresh DB after invalid posts: pool and token preserved, no movements, no new Update audit
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var updateAuditsCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == tool.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.RowVersion, Is.EqualTo(tool.RowVersion), "RowVersion token must be preserved.");
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity), "Available pool must be preserved.");
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.Movements, Is.Empty, "No movements must be created after invalid posts.");
            Assert.That(updateAuditsCount, Is.EqualTo(0), "No Update audit history must be created after invalid posts.");
        });
    }

    [TestCase(0, InventoryItemValidationCodes.QuantityOutOfRange)]
    [TestCase(-1, InventoryItemValidationCodes.QuantityOutOfRange)]
    public async Task RecordToolPurchase_Validation_QuantityOutOfRange_ReturnsValidationError(int quantity, string expectedCode)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Validation Qty Tool");

        var request = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddMinutes(-1), quantity, 50000m, "Note", tool.RowVersion);
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);
        await AssertValidationErrorAsync(response, "quantity", expectedCode);
    }

    [TestCase(-0.01, InventoryItemValidationCodes.AmountOutOfRange)]
    [TestCase(10000000000000000.00, InventoryItemValidationCodes.AmountOutOfRange)]
    [TestCase(10.555, InventoryItemValidationCodes.AmountOutOfRange)]
    public async Task RecordToolPurchase_Validation_AmountOutOfRange_ReturnsValidationError(decimal amount, string expectedCode)
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Validation Amt Tool");

        var request = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddMinutes(-1), 5, amount, "Note", tool.RowVersion);
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);
        await AssertValidationErrorAsync(response, "amount", expectedCode);
    }

    [Test]
    public async Task RecordToolPurchase_Validation_PurchasedAtOutOfRange_ReturnsValidationError()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Validation Date Tool");

        // Future purchasedAt
        var futureRequest = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddDays(1), 5, 50000m, "Note", tool.RowVersion);
        var futureResponse = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", futureRequest, JsonOptions);
        await AssertValidationErrorAsync(futureResponse, "purchasedAt", InventoryItemValidationCodes.PurchasedAtOutOfRange);

        // DateTimeOffset.MinValue
        var minRequest = new RecordToolPurchaseRequest(DateTimeOffset.MinValue, 5, 50000m, "Note", tool.RowVersion);
        var minResponse = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", minRequest, JsonOptions);
        await AssertValidationErrorAsync(minResponse, "purchasedAt", InventoryItemValidationCodes.PurchasedAtOutOfRange);
    }

    [Test]
    public async Task RecordToolPurchase_Validation_RowVersionWrongLength_ReturnsValidationError()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Validation Version Tool");

        var request = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddMinutes(-1), 5, 50000m, "Note", [1, 2, 3, 4, 5, 6, 7]);
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);
        await AssertValidationErrorAsync(response, "rowVersion", InventoryItemValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public async Task RecordToolPurchase_Validation_NoteTooLong_ReturnsValidationError()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Validation Note Tool");

        var longNote = new string('A', 501);
        var request = new RecordToolPurchaseRequest(Clock.GetUtcNow().AddMinutes(-1), 5, 50000m, longNote, tool.RowVersion);
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);
        await AssertValidationErrorAsync(response, "note", InventoryItemValidationCodes.NoteTooLong);
    }

    [Test]
    public async Task RecordToolPurchase_ModelBinding_InvalidTypesAndMalformedPayloads_Returns400Or415()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Binding Tool");

        var validRowVersionBase64 = Convert.ToBase64String(tool.RowVersion);
        var nowIso = Clock.GetUtcNow().AddMinutes(-1).ToString("O");

        // Case 1: Fraction in quantity
        using var fractionContent = new StringContent(
            $$"""{"purchasedAt":"{{nowIso}}","quantity":2.5,"amount":10000,"note":"test","rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resFraction = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", fractionContent);
        await AssertValidationErrorAsync(resFraction, "quantity", ApiErrorCodes.InvalidInputType);

        // Case 2: Integer overflow in quantity
        using var overflowContent = new StringContent(
            $$"""{"purchasedAt":"{{nowIso}}","quantity":2147483648,"amount":10000,"note":"test","rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resOverflow = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", overflowContent);
        await AssertValidationErrorAsync(resOverflow, "quantity", ApiErrorCodes.InvalidInputType);

        // Case 3: Numeric string in quantity
        using var stringQtyContent = new StringContent(
            $$"""{"purchasedAt":"{{nowIso}}","quantity":"5","amount":10000,"note":"test","rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resStringQty = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", stringQtyContent);
        await AssertValidationErrorAsync(resStringQty, "quantity", ApiErrorCodes.InvalidInputType);

        // Case 4: Numeric string in amount
        using var stringAmtContent = new StringContent(
            $$"""{"purchasedAt":"{{nowIso}}","quantity":5,"amount":"10000","note":"test","rowVersion":"{{validRowVersionBase64}}"}""",
            Encoding.UTF8, "application/json");
        var resStringAmt = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", stringAmtContent);
        await AssertValidationErrorAsync(resStringAmt, "amount", ApiErrorCodes.InvalidInputType);

        // Case 5: Malformed base64 rowVersion
        using var badBase64Content = new StringContent(
            $$"""{"purchasedAt":"{{nowIso}}","quantity":5,"amount":10000,"note":"test","rowVersion":"!!!not-valid-base64"}""",
            Encoding.UTF8, "application/json");
        var resBadBase64 = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", badBase64Content);
        await AssertValidationErrorAsync(resBadBase64, "rowVersion", ApiErrorCodes.InvalidInputType);

        // Case 6: Malformed JSON syntax
        using var malformedJsonContent = new StringContent(
            "{ bad syntax json",
            Encoding.UTF8, "application/json");
        var resMalformedJson = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", malformedJsonContent);
        Assert.That(resMalformedJson.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(resMalformedJson.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var docMalformed = JsonDocument.Parse(await resMalformedJson.Content.ReadAsStringAsync());
        Assert.That(docMalformed.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ValidationErrorCodes.ValidationFailed));
        var valErrors = docMalformed.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(valErrors.Any(e => e.GetProperty("code").GetString() == ApiErrorCodes.InvalidJsonFormat), Is.True);

        // Case 7: Wrong Content-Type
        using var textPlainContent = new StringContent("some plain text", Encoding.UTF8, "text/plain");
        var resWrongType = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", textPlainContent);
        Assert.Multiple(() =>
        {
            Assert.That(resWrongType.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
            Assert.That(resWrongType.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });
        using var docWrongType = JsonDocument.Parse(await resWrongType.Content.ReadAsStringAsync());
        Assert.That(docWrongType.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ApiErrorCodes.UnsupportedMediaType));
    }

    // =========================================================================
    // 4. ACCEPTED VARIATIONS (TC70-04)
    // =========================================================================

    [Test]
    public async Task RecordToolPurchase_AcceptedVariations_PurchasedAtAndNotesAndTrailingZeros_Succeed()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Variations Tool");

        // 1. Backdate: 10 days in past
        var backdateReq = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddDays(-10), 1, 10.50m, null, tool.RowVersion);
        var res1 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", backdateReq, JsonOptions);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Get updated token
        var get1 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}");
        var tool1 = await get1.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(tool1, Is.Not.Null);

        // 2. Exact clock now + whitespace note (normalized to null in DB)
        var exactClockReq = new RecordToolPurchaseRequest(
            Clock.GetUtcNow(), 2, 20m, "   ", tool1!.RowVersion);
        var res2 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", exactClockReq, JsonOptions);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Get updated token
        var get2 = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}");
        var tool2 = await get2.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(tool2, Is.Not.Null);

        // 3. Offset UTC (+07:00) + exact 500-char note
        var offsetTimestamp = new DateTimeOffset(2026, 11, 8, 15, 30, 0, TimeSpan.FromHours(7));
        var note500 = new string('N', 500);
        var offsetReq = new RecordToolPurchaseRequest(
            offsetTimestamp, 3, 30m, note500, tool2!.RowVersion);
        var res3 = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", offsetReq, JsonOptions);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify DB
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(6m)); // 1 + 2 + 3
            Assert.That(reloaded.Movements, Has.Count.EqualTo(3));

            var m1 = reloaded.Movements.Single(m => m.Quantity == 1);
            Assert.That(m1.Amount, Is.EqualTo(10.50m));
            Assert.That(m1.Note, Is.Null);

            var m2 = reloaded.Movements.Single(m => m.Quantity == 2);
            Assert.That(m2.Note, Is.Null, "Whitespace note must normalize to null.");

            var m3 = reloaded.Movements.Single(m => m.Quantity == 3);
            Assert.That(m3.MovementDate, Is.EqualTo(offsetTimestamp.ToUniversalTime()), "Offset time must normalize to UTC.");
            Assert.That(m3.Note, Is.EqualTo(note500));
        });
    }

    // =========================================================================
    // 5. SECURITY & ACTOR PURITY (TC70-05)
    // =========================================================================

    [Test]
    public async Task RecordToolPurchase_Security_AuthenticationAndAuthorization_EnforcesAccessControl()
    {
        var (client, orchardAId, ownerAId, _) = await SetupOwnerAsync();
        var (_, orchardBId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var toolInA = await CreateToolItemAsync(client, orchardAId, unitId, "Security Tool A");

        var validReq = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-1), 1, 100m, "Security test", toolInA.RowVersion);

        // 1. Anonymous request -> 401
        using var anonClient = _factory.CreateClient();
        var anonRes = await anonClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{toolInA.Id}/tool-purchases", validReq, JsonOptions);
        Assert.That(anonRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 2. Invalid JWT token -> 401
        using var invalidTokenClient = _factory.CreateClient();
        invalidTokenClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");
        var invalidTokenRes = await invalidTokenClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{toolInA.Id}/tool-purchases", validReq, JsonOptions);
        Assert.That(invalidTokenRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 3. Non-owner role (CooperativeRepresentative) -> 403
        var (nonOwnerClient, _, _, _) = await SetupOwnerAsync(Roles.CooperativeRepresentative);
        var nonOwnerRes = await nonOwnerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{toolInA.Id}/tool-purchases", validReq, JsonOptions);
        Assert.That(nonOwnerRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        // 4. Missing orchard -> 404 MemberOrchard.NotFound
        var missingOrchardId = Guid.NewGuid();
        var missingOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{missingOrchardId}/inventory-items/{toolInA.Id}/tool-purchases", validReq, JsonOptions);
        await AssertProblemAsync(missingOrchardRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(missingOrchardId).Code);

        // 5. Foreign orchard (Owner A calls Orchard B) -> 404 MemberOrchard.NotFound
        var foreignOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardBId}/inventory-items/{toolInA.Id}/tool-purchases", validReq, JsonOptions);
        await AssertProblemAsync(foreignOrchardRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFound(orchardBId).Code);

        // 6. Missing item -> 404 InventoryItem.NotFound
        var missingItemId = Guid.NewGuid();
        var missingItemRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardAId}/inventory-items/{missingItemId}/tool-purchases", validReq, JsonOptions);
        await AssertProblemAsync(missingItemRes, HttpStatusCode.NotFound, InventoryItemErrors.NotFound(missingItemId).Code);

        // 7. Cross-orchard item -> 404 InventoryItem.NotFound (item is in Orchard A, but requested under Orchard B)
        var crossOrchardRes = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardBId}/inventory-items/{toolInA.Id}/tool-purchases", validReq, JsonOptions);
        // Orchard B does not belong to caller A, so 404 MemberOrchard.NotFound returned before item lookup
        Assert.That(crossOrchardRes.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task RecordToolPurchase_Security_ExtraPropertiesDoNotSpoofActorOrState()
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Anti Spoof Tool");

        var spoofedUserId = Guid.NewGuid();
        var nowIso = Clock.GetUtcNow().AddMinutes(-1).ToString("O");
        var versionBase64 = Convert.ToBase64String(tool.RowVersion);

        // Send payload containing unauthorized extra fields
        var spoofPayload = $$"""
        {
            "purchasedAt": "{{nowIso}}",
            "quantity": 3,
            "amount": 75000,
            "note": "Anti-spoof payload",
            "rowVersion": "{{versionBase64}}",
            "actorId": "{{spoofedUserId}}",
            "userId": "{{spoofedUserId}}",
            "changedBy": "{{spoofedUserId}}",
            "sourceType": "CooperativeHandover",
            "sourceReferenceId": "{{Guid.NewGuid()}}",
            "unitPrice": 1.0,
            "onHandQuantity": 999,
            "availableQuantity": 999,
            "weightedAverageCost": 500
        }
        """;

        using var content = new StringContent(spoofPayload, Encoding.UTF8, "application/json");
        var response = await client.PostAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == tool.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            // Actor purity: ChangedBy is authenticated user, never spoofed
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ChangedBy, Is.Not.EqualTo(spoofedUserId));

            // State purity: pools and movements cannot be forced by client payload
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity + 3));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.WeightedAverageCost, Is.Null);

            var movement = reloaded.Movements.Single();
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.PrivatePurchase));
            Assert.That(movement.SourceReferenceId, Is.Null);
            Assert.That(movement.UnitPrice, Is.EqualTo(25000m));
        });
    }

    // =========================================================================
    // 6. STATE RULES (TC70-06)
    // =========================================================================

    [Test]
    public async Task RecordToolPurchase_State_ConsumableMaterial_Returns400InvalidItemType()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "State Material Item");

        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-1), 1, 100m, "Attempt material tool purchase", material.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/tool-purchases", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.InvalidItemType.Code);
    }

    [Test]
    public async Task RecordToolPurchase_State_RetiredTool_Returns409ItemRetired()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "State Retired Tool");

        // Retire tool in DB
        using (var retireScope = _factory.Services.CreateScope())
        {
            var db = retireScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var itemToRetire = await db.InventoryItems.SingleAsync(i => i.Id == tool.Id);
            Assert.That(itemToRetire.Retire().IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        // Get fresh token
        using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}");
        var retiredTool = await getResp.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(retiredTool, Is.Not.Null);

        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-1), 1, 100m, "Attempt retired purchase", retiredTool!.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, InventoryItemErrors.ItemRetired.Code);
    }

    [Test]
    public async Task RecordToolPurchase_State_InactiveOrchardAndInactiveUnit_StillAllowPurchase()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Inactive Orchard and Unit Tool");

        // Inactivate orchard and unit in DB
        using (var inactivateScope = _factory.Services.CreateScope())
        {
            var db = inactivateScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchardEntity = await db.MemberOrchards.SingleAsync(o => o.Id == orchardId);
            Assert.That(orchardEntity.Deactivate("Seasonal maintenance").IsSuccess, Is.True);

            var unitEntity = await db.Units.SingleAsync(u => u.Id == unitId);
            Assert.That(unitEntity.Retire().IsSuccess, Is.True);

            await db.SaveChangesAsync();
        }

        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-1), 4, 80000m, "Purchase on inactive orchard/unit", tool.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == tool.Id);

        Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity + 4));
    }

    // =========================================================================
    // 7. POOL ISOLATION AND COST REGRESSION (TC70-07)
    // =========================================================================

    [Test]
    public async Task RecordToolPurchase_PoolIsolation_PreservesExistingPoolsAndMovementsAndNoOperationalExpense()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Pool Isolation Tool");

        // Seed 5 non-zero pools
        using (var poolScope = _factory.Services.CreateScope())
        {
            var db = poolScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbItem = await db.InventoryItems.SingleAsync(i => i.Id == tool.Id);
            db.Entry(dbItem).Property(x => x.AvailableQuantity).CurrentValue = 5m;
            db.Entry(dbItem).Property(x => x.ReservedQuantity).CurrentValue = 2m;
            db.Entry(dbItem).Property(x => x.DamagedQuantity).CurrentValue = 1m;
            db.Entry(dbItem).Property(x => x.LostQuantity).CurrentValue = 1m;
            db.Entry(dbItem).Property(x => x.RetiredQuantity).CurrentValue = 3m;

            // Seed an existing movement
            var existingMovement = InventoryMovement.CreateToolPurchase(
                tool.Id,
                Clock.GetUtcNow().AddDays(-30),
                5,
                10000m,
                50000m,
                MovementSourceType.PrivatePurchase,
                null,
                "Initial purchase movement");
            await db.InventoryMovements.AddAsync(existingMovement);

            await db.SaveChangesAsync();
        }

        // Get fresh token
        using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}");
        var toolWithPools = await getResp.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(toolWithPools, Is.Not.Null);

        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-2), 10, 200000m, "Add 10 tools to isolated pools", toolWithPools!.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Reload fresh DbContext
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var expenseCount = await verifyDb.OperationalExpenses.AsNoTracking().CountAsync(e => e.MemberOrchardId == orchardId);

        Assert.Multiple(() =>
        {
            // Only Available increases
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(15m)); // 5 + 10

            // Other 4 pools completely unchanged
            Assert.That(reloaded.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(reloaded.DamagedQuantity, Is.EqualTo(1m));
            Assert.That(reloaded.LostQuantity, Is.EqualTo(1m));
            Assert.That(reloaded.RetiredQuantity, Is.EqualTo(3m));

            // OnHand and WAC untouched
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.WeightedAverageCost, Is.Null);

            // Previous movement retained, exactly 1 new movement added
            var movementsList = reloaded.Movements.OrderBy(m => m.MovementDate).ToList();
            Assert.That(movementsList, Has.Count.EqualTo(2));
            Assert.That(movementsList[0].Note, Is.EqualTo("Initial purchase movement"));
            Assert.That(movementsList[1].Note, Is.EqualTo("Add 10 tools to isolated pools"));

            // Operational expenses untouched
            Assert.That(expenseCount, Is.EqualTo(0));
        });
    }

    // =========================================================================
    // 8. CONCURRENCY: STALE VERSION & REPLAY TOKEN (TC70-08)
    // =========================================================================

    [Test]
    public async Task RecordToolPurchase_Concurrency_StaleVersionAndReplayTokenReturns409()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Concurrency Tool");

        // 1. Separate stale version (arbitrary modified 8-byte rowVersion)
        var staleVersion = (byte[])tool.RowVersion.Clone();
        staleVersion[0] = (byte)(staleVersion[0] ^ 0xFF);

        var staleReq = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-2), 1, 100m, "Stale version attempt", staleVersion);

        using var staleResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", staleReq, JsonOptions);

        await AssertProblemAsync(staleResponse, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // 2. Successful first purchase with original version
        var originalReq = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-2), 2, 200m, "Original version win", tool.RowVersion);

        using var firstResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", originalReq, JsonOptions);

        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Replay original token after success -> 409 ConcurrencyConflict
        using var replayResponse = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", originalReq, JsonOptions);

        await AssertProblemAsync(replayResponse, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // Verify fresh DB: only the first purchase was recorded
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
        var auditUpdates = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == tool.Id && h.Action == "Update").ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity + 2));
            Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
            Assert.That(auditUpdates, Has.Count.EqualTo(1));
        });
    }
}
