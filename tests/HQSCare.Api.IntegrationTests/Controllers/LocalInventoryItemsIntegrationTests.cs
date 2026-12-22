using System.Data.SqlTypes;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class LocalInventoryItemsIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(TestJsonOptions.CaseInsensitive)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static bool _hasUndrainedServerRequest;
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _hasUndrainedServerRequest = false;
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        if (_hasUndrainedServerRequest)
        {
            Assert.Fail("Previous test failed to drain server-side request pipeline within deadline. Cannot continue tests on undrained server state.");
        }

        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client?.Dispose();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (!_hasUndrainedServerRequest)
        {
            await _factory.DisposeAsync();
        }
    }

    private void SetAuthorizationHeader(string token)
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<(MemberOrchard Orchard, Unit Unit, string Token, Guid UserId)> SeedOrchardAndUnitAsync(
        string orchardCode = "VO-INV-01",
        string unitCode = "BAG",
        bool unitInactive = false)
    {
        var auth = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = orchardCode.Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create($"Test Orchard {Guid.NewGuid():N}", "Ben Tre");
        orchard.AssignOwner(auth.UserId);
        context.MemberOrchards.Add(orchard);
        context.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);

        var unit = Unit.Create(unitCode, "Bag 50kg");
        if (unitInactive)
        {
            unit.Retire();
        }
        context.Units.Add(unit);

        await context.SaveChangesAsync();

        return (orchard, unit, auth.Token, auth.UserId);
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

    private static async Task AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
    }

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response,
        string expectedField,
        string expectedValidationCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(ValidationErrorCodes.ValidationFailed));

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var matchingError = validationErrors.FirstOrDefault(e =>
            string.Equals(e.GetProperty("field").GetString(), expectedField, StringComparison.OrdinalIgnoreCase));

        Assert.That(matchingError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Must have validation error for field '{expectedField}'.");
        Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(expectedValidationCode));
    }

    [Test]
    public async Task CreateLocalMaterial_Success_ShouldReturn201WithLocationAndDeferredRowVersionAndAudit()
    {
        var (orchard, unit, token, userId) = await SeedOrchardAndUnitAsync("VO-MAT-01", "KG-01");
        var packageUnitId = await SeedUnitAsync();
        SetAuthorizationHeader(token);

        var request = new CreateLocalMaterialRequest(
            "Organic NPK Fertilizer",
            unit.Id,
            1.5000m,
            packageUnitId);

        var response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(response.Headers.Location, Is.Not.Null);

        var dto = await response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.MemberOrchardId, Is.EqualTo(orchard.Id));
            Assert.That(dto.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
            Assert.That(dto.ItemName, Is.EqualTo("Organic NPK Fertilizer"));
            Assert.That(dto.StockUnitId, Is.EqualTo(unit.Id));
            Assert.That(dto.StockUnitCode, Is.EqualTo(unit.Code));
            Assert.That(dto.ConversionFactor, Is.EqualTo(1.5000m));
            Assert.That(dto.PurchasePackage, Is.Null);
            Assert.That(dto.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(dto.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(dto.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(dto.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(dto.MaterialAvailableQuantity, Is.EqualTo(0m));
            Assert.That(dto.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(response.Headers.Location!.ToString(), Is.EqualTo($"/api/orchards/{orchard.Id}/inventory-items/{dto.Id}"));
        });

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbItem = await context.InventoryItems.FirstOrDefaultAsync(x => x.Id == dto!.Id);
        Assert.Multiple(() =>
        {
            Assert.That(dbItem, Is.Not.Null);
            Assert.That(Convert.ToBase64String(dbItem!.RowVersion), Is.EqualTo(dto!.RowVersion));
            Assert.That(dbItem.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.MaterialAvailableQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(dbItem.InputProductId, Is.Null);
            Assert.That(dbItem.WeightedAverageCost, Is.Null);
        });

        var hasMovements = await context.InventoryMovements.AnyAsync(m => m.InventoryItemId == dto!.Id);
        Assert.That(hasMovements, Is.False, "New inventory item must have no inventory movements.");

        var timeProvider = _factory.Services.GetRequiredService<TimeProvider>();
        var utcNow = timeProvider.GetUtcNow();

        var audit = await context.ChangeHistories.FirstOrDefaultAsync(x => x.EntityId == dto!.Id && x.Action == "Create");
        Assert.Multiple(() =>
        {
            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.EntityType, Is.EqualTo("InventoryItem"));
            Assert.That(audit.ChangedBy, Is.EqualTo(userId));
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audit.ChangedAt, Is.EqualTo(utcNow).Within(TimeSpan.FromMinutes(2)));
            Assert.That(audit.ClientIp, Is.Not.Null);
            Assert.That(audit.NewValues, Does.Not.Contain(audit.ClientIp), "IP must not be copied into JSON metadata.");
            Assert.That(audit.OldValues, Is.Null);
        });
    }

    [Test]
    public async Task CreateLocalTool_Success_ShouldReturn201WithLocationAndFreshDbStateAndAudit()
    {
        var (orchard, unit, token, userId) = await SeedOrchardAndUnitAsync("VO-TOOL-01", "PCS-01");
        SetAuthorizationHeader(token);

        var request = new CreateLocalToolRequest(
            "Multi-function Pruning Shears",
            unit.Id);

        var response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/tools",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(response.Headers.Location, Is.Not.Null);

        var dto = await response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.MemberOrchardId, Is.EqualTo(orchard.Id));
            Assert.That(dto.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
            Assert.That(dto.ItemName, Is.EqualTo("Multi-function Pruning Shears"));
            Assert.That(dto.StockUnitId, Is.EqualTo(unit.Id));
            Assert.That(dto.StockUnitCode, Is.EqualTo(unit.Code));
            Assert.That(dto.ConversionFactor, Is.EqualTo(1.0m));
            Assert.That(dto.PurchasePackage, Is.Null);
            Assert.That(dto.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(dto.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(dto.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(dto.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(response.Headers.Location!.ToString(), Is.EqualTo($"/api/orchards/{orchard.Id}/inventory-items/{dto.Id}"));
        });

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbItem = await context.InventoryItems.FirstOrDefaultAsync(x => x.Id == dto!.Id);
        Assert.Multiple(() =>
        {
            Assert.That(dbItem, Is.Not.Null);
            Assert.That(Convert.ToBase64String(dbItem!.RowVersion), Is.EqualTo(dto!.RowVersion));
            Assert.That(dbItem.ConversionFactor, Is.EqualTo(1.0m));
            Assert.That(dbItem.PurchasePackage, Is.Null);
            Assert.That(dbItem.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.LostQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.RetiredQuantity, Is.EqualTo(0m));
            Assert.That(dbItem.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(dbItem.InputProductId, Is.Null);
            Assert.That(dbItem.WeightedAverageCost, Is.Null);
        });

        var hasMovements = await context.InventoryMovements.AnyAsync(m => m.InventoryItemId == dto!.Id);
        Assert.That(hasMovements, Is.False, "New tool item must have no inventory movements.");

        var timeProvider = _factory.Services.GetRequiredService<TimeProvider>();
        var utcNow = timeProvider.GetUtcNow();

        var audit = await context.ChangeHistories.FirstOrDefaultAsync(x => x.EntityId == dto!.Id && x.Action == "Create");
        Assert.Multiple(() =>
        {
            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.EntityType, Is.EqualTo("InventoryItem"));
            Assert.That(audit.ChangedBy, Is.EqualTo(userId));
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audit.ChangedAt, Is.EqualTo(utcNow).Within(TimeSpan.FromMinutes(2)));
            Assert.That(audit.ClientIp, Is.Not.Null);
            Assert.That(audit.NewValues, Does.Not.Contain(audit.ClientIp), "IP must not be copied into JSON metadata.");
            Assert.That(audit.OldValues, Is.Null);
        });
    }

    [Test]
    public async Task CreateLocalMaterial_WhenPreCommitFaultOccurs_ShouldRollbackBothItemAndAudit()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-ROLLBACK-01", "UNIT-RB-01");
        var packageUnitId = await SeedUnitAsync();
        SetAuthorizationHeader(token);

        _factory.PublicationInterceptor.Reset();

        var itemSqlWriteObserved = false;
        var auditSqlWriteObserved = false;
        var faultTriggered = false;

        _factory.PublicationInterceptor.OnTransactionCommittingAsync = _ =>
        {
            lock (_factory.PublicationInterceptor.ExecutedCommands)
            {
                itemSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("InventoryItems", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));

                auditSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
            }

            if (itemSqlWriteObserved && auditSqlWriteObserved)
            {
                faultTriggered = true;
                throw new InvalidOperationException("Simulated pre-commit database transaction fault after SQL write.");
            }

            return Task.CompletedTask;
        };

        try
        {
            var request = new CreateLocalMaterialRequest(
                "Rollback Test Material",
                unit.Id,
                2.0m,
                packageUnitId);

            var response = await _client.PostAsJsonAsync(
                $"/api/orchards/{orchard.Id}/inventory-items/materials",
                request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.Multiple(() =>
            {
                Assert.That(itemSqlWriteObserved, Is.True, "Item SQL INSERT command must have executed in transaction before fault.");
                Assert.That(auditSqlWriteObserved, Is.True, "Audit SQL INSERT command must have executed in transaction before fault.");
                Assert.That(faultTriggered, Is.True, "Fault must have been triggered prior to transaction commit.");
            });

            using var verifyScope = _factory.Services.CreateScope();
            var verifyContext = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var itemExists = await verifyContext.InventoryItems
                .AnyAsync(x => x.MemberOrchardId == orchard.Id && x.ItemName == "Rollback Test Material");
            var auditExists = await verifyContext.ChangeHistories
                .AnyAsync(x => x.EntityType == "InventoryItem" && x.NewValues != null && x.NewValues.Contains("Rollback Test Material"));

            Assert.Multiple(() =>
            {
                Assert.That(itemExists, Is.False, "Item must be rolled back and absent from database after pre-commit failure.");
                Assert.That(auditExists, Is.False, "Audit must be rolled back and absent from database after pre-commit failure.");
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }
    }

    [Test]
    public async Task CreateLocalItem_WhenUnauthenticated_ShouldReturn401()
    {
        var orchardId = Guid.NewGuid();
        var request = new CreateLocalToolRequest("Shears", Guid.NewGuid());

        var response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/tools",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task CreateLocalItem_WhenForbiddenRole_ShouldReturn403()
    {
        var (orchard, unit, _, _) = await SeedOrchardAndUnitAsync("VO-FORBID-01", "UNIT-FB-01");
        var forbiddenAuth = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        SetAuthorizationHeader(forbiddenAuth.Token);

        var request = new CreateLocalToolRequest("Shears", unit.Id);
        var response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/tools",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task CreateLocalItem_WhenOrchardOwnedByAnotherUser_ShouldReturn404()
    {
        var (orchardA, unitA, tokenA, _) = await SeedOrchardAndUnitAsync("VO-OWN-A", "UNIT-A");
        var (orchardB, _, _, _) = await SeedOrchardAndUnitAsync("VO-OWN-B", "UNIT-B");

        SetAuthorizationHeader(tokenA);

        var request = new CreateLocalToolRequest("Foreign Shears", unitA.Id);
        var response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchardB.Id}/inventory-items/tools",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task CreateLocalItem_WhenStockUnitNotFound_ShouldReturn404()
    {
        var (orchard, _, token, _) = await SeedOrchardAndUnitAsync("VO-UNITMISS-01", "UNIT-EX-01");
        SetAuthorizationHeader(token);

        var missingUnitId = Guid.NewGuid();
        var request = new CreateLocalToolRequest("Shears", missingUnitId);
        var response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/tools",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task CreateLocalItem_WhenStockUnitInactive_ShouldReturn409()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-INACTIVE-01", "UNIT-INACT-01", unitInactive: true);
        SetAuthorizationHeader(token);

        var request = new CreateLocalToolRequest("Shears", unit.Id);
        var response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/tools",
            request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [TestCase("0.00001")]
    [TestCase("100000000000000")]
    [TestCase("0")]
    [TestCase("-1")]
    public async Task CreateLocalMaterial_WhenFactorPrecisionInvalidOrOutOfRange_ShouldReturn400(string invalidFactorString)
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync($"VO-FCTR-{Guid.NewGuid():N}"[..15], $"UN-{Guid.NewGuid():N}"[..10]);
        SetAuthorizationHeader(token);

        var json = $"{{\"itemName\": \"Bio-fertilizer\", \"stockUnitId\": \"{unit.Id}\", \"conversionFactor\": {invalidFactorString}}}";
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _client.PostAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task CreateLocalMaterial_WhenConversionFactorOmitted_ShouldDefaultToOneAndReturn201WithFreshPersistence()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-MAT-OMIT-01", "UNIT-OM-01");
        SetAuthorizationHeader(token);

        var jsonOmitted = $"{{\"itemName\": \"Omitted Factor Material\", \"stockUnitId\": \"{unit.Id}\"}}";
        var contentOmitted = new StringContent(jsonOmitted, System.Text.Encoding.UTF8, "application/json");

        var responseOmitted = await _client.PostAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            contentOmitted);

        Assert.That(responseOmitted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await responseOmitted.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.ConversionFactor, Is.EqualTo(1.0m));
        });

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbItem = await context.InventoryItems.FirstOrDefaultAsync(x => x.Id == dto!.Id);
        Assert.Multiple(() =>
        {
            Assert.That(dbItem, Is.Not.Null);
            Assert.That(dbItem!.ConversionFactor, Is.EqualTo(1.0m));
        });
    }

    [Test]
    public async Task CreateLocalMaterial_WhenConversionFactorExplicitNull_ShouldReturn400WithRequiredCode()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-MAT-NULL-01", "UNIT-NL-01");
        SetAuthorizationHeader(token);

        var jsonNull = $"{{\"itemName\": \"Null Factor Material\", \"stockUnitId\": \"{unit.Id}\", \"conversionFactor\": null}}";
        var contentNull = new StringContent(jsonNull, System.Text.Encoding.UTF8, "application/json");

        var responseNull = await _client.PostAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            contentNull);

        await AssertValidationErrorAsync(
            responseNull,
            "conversionFactor",
            InventoryItemValidationCodes.ConversionFactorRequired);
    }

    [Test]
    public async Task CreateLocalMaterial_WhenConversionFactorPassedAsString_ShouldRejectWith400()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-STRNUM-01", "UNIT-SN-01");
        SetAuthorizationHeader(token);

        var json = $"{{\"itemName\": \"String Number Material\", \"stockUnitId\": \"{unit.Id}\", \"conversionFactor\": \"1.5000\"}}";
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _client.PostAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task CreateLocalTool_WhenFactorOmitted_ShouldDefaultToOneAndSucceed()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-TOOL-OMIT-01", "UNIT-TOM-01");
        SetAuthorizationHeader(token);

        var jsonToolOmitted = $"{{\"itemName\": \"Gardening Shovel\", \"stockUnitId\": \"{unit.Id}\"}}";
        var contentToolOmitted = new StringContent(jsonToolOmitted, System.Text.Encoding.UTF8, "application/json");

        var response = await _client.PostAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/tools",
            contentToolOmitted);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.ConversionFactor, Is.EqualTo(1.0m));
        });
    }

    [Test]
    public async Task CreateLocalMaterial_WhenTrailingZeros_ShouldPassValidation()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-TRAIL-01", "UNIT-TR-01");
        var packageUnitId = await SeedUnitAsync();
        SetAuthorizationHeader(token);

        var json = $"{{\"itemName\": \"Trailing Zero Material\", \"stockUnitId\": \"{unit.Id}\", \"conversionFactor\": 1.50000, \"purchasePackageUnitId\": \"{packageUnitId}\"}}";
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _client.PostAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.ConversionFactor, Is.EqualTo(1.5000m));
        });
    }

    [Test]
    public async Task GetById_WhenItemBelongsToDifferentOrchardOwnedBySameActor_ShouldReturn404WithItemNotFound()
    {
        var (orchardA, _, tokenA, _) = await SeedOrchardAndUnitAsync("VO-MIS-A", "UNIT-MA");
        var (orchardB, unitB, tokenB, _) = await SeedOrchardAndUnitAsync("VO-MIS-B", "UNIT-MB");

        SetAuthorizationHeader(tokenB);
        var matRequest = new CreateLocalMaterialRequest("Material Orchard B", unitB.Id, 1.0m, null);
        var createMatResponse = await _client.PostAsJsonAsync($"/api/orchards/{orchardB.Id}/inventory-items/materials", matRequest);
        var createdMat = await createMatResponse.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);

        SetAuthorizationHeader(tokenA);
        var mismatchResponse = await _client.GetAsync($"/api/orchards/{orchardA.Id}/inventory-items/{createdMat!.Id}");
        await AssertProblemDetailsAsync(mismatchResponse, HttpStatusCode.NotFound, "InventoryItem.NotFound");
    }

    [Test]
    public async Task GetById_WhenOrchardOwnedByAnotherUser_ShouldReturn404WithOrchardNotFound()
    {
        var (orchardA, unitA, tokenA, _) = await SeedOrchardAndUnitAsync("VO-DET-A", "UNIT-DA");
        var (orchardB, _, _, _) = await SeedOrchardAndUnitAsync("VO-DET-B", "UNIT-DB");

        SetAuthorizationHeader(tokenA);

        var matRequest = new CreateLocalMaterialRequest("Material Orchard A", unitA.Id, 1.0m, null);
        var createMatResponse = await _client.PostAsJsonAsync($"/api/orchards/{orchardA.Id}/inventory-items/materials", matRequest);
        var createdMat = await createMatResponse.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);

        var foreignResponse = await _client.GetAsync($"/api/orchards/{orchardB.Id}/inventory-items/{createdMat!.Id}");
        await AssertProblemDetailsAsync(foreignResponse, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
    }

    [Test]
    public async Task GetPaged_WhenOrchardOwnedByAnotherUser_ShouldReturn404WithOrchardNotFound()
    {
        var (_, _, tokenA, _) = await SeedOrchardAndUnitAsync("VO-LST-A", "UNIT-LA");
        var (orchardB, _, _, _) = await SeedOrchardAndUnitAsync("VO-LST-B", "UNIT-LB");

        SetAuthorizationHeader(tokenA);

        var response = await _client.GetAsync($"/api/orchards/{orchardB.Id}/inventory-items");
        await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
    }

    [Test]
    public async Task GetById_Success_ShouldReturnExpectedDto()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-GETBYID-01", "UNIT-GBI-01");
        var packageUnitId = await SeedUnitAsync();
        SetAuthorizationHeader(token);

        var matRequest = new CreateLocalMaterialRequest("Detail Test Material", unit.Id, 1.25m, packageUnitId);
        var createResponse = await _client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/inventory-items/materials", matRequest);
        var createdItem = await createResponse.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);

        var response = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items/{createdItem!.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto = await response.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Id, Is.EqualTo(createdItem.Id));
            Assert.That(dto.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(dto.ItemName, Is.EqualTo("Detail Test Material"));
            Assert.That(dto.StockUnitName, Is.EqualTo(unit.Name));
            Assert.That(dto.ConversionFactor, Is.EqualTo(1.25m));
            Assert.That(dto.PurchasePackage, Is.Null);
            Assert.That(dto.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public async Task GetPaged_ShouldFilterByStatusAndSearchTerm_AndEnforceStableOrderingWithPagination()
    {
        var (orchard, unit, token, _) = await SeedOrchardAndUnitAsync("VO-PAGED-01", "UNIT-PG-01");
        var packageUnitId = await SeedUnitAsync();
        SetAuthorizationHeader(token);

        // Seed 4 items:
        // Item 1: Name "Alpha Item", Material, Active
        var item1Response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            new CreateLocalMaterialRequest("Alpha Item", unit.Id, 1.0m, null));
        var item1 = await item1Response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);

        // Item 2: Name "Beta Tool", Tool, Active
        var item2Response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/tools",
            new CreateLocalToolRequest("Beta Tool", unit.Id));
        var item2 = await item2Response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);

        // Item 3: Name "Beta Tool", Material, Active (same name to test secondary sort by Id ASC!)
        // The API now rejects a second active item with the same name (SPEC §22.6), but rows saved before that rule
        // can still share a name, so the tie-break is still needed: create it under another name, then rename it in SQL.
        var item3Response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/materials",
            new CreateLocalMaterialRequest("Beta Tool legacy", unit.Id, 2.0m, packageUnitId));
        Assert.That(item3Response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var item3 = await item3Response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        using (var renameScope = _factory.Services.CreateScope())
        {
            var db = renameScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [InventoryItems] SET [ItemName] = N'Beta Tool' WHERE [Id] = {item3!.Id}");
        }

        // Item 4: Name "Gamma Retired", Tool, then retired in DB
        var item4Response = await _client.PostAsJsonAsync(
            $"/api/orchards/{orchard.Id}/inventory-items/tools",
            new CreateLocalToolRequest("Gamma Retired", unit.Id));
        var item4 = await item4Response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbItem4 = await db.InventoryItems.FirstAsync(x => x.Id == item4!.Id);
            dbItem4.Retire();
            await db.SaveChangesAsync();
        }

        // Test status omitted -> returns all 4 items
        var omittedStatusResponse = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?pageNumber=1&pageSize=10");
        Assert.That(omittedStatusResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var omittedList = await omittedStatusResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(omittedList, Is.Not.Null);
            Assert.That(omittedList!.Metadata.TotalCount, Is.EqualTo(4));
        });

        // Test status=Active -> returns 3 active items
        var activeStatusResponse = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?status=Active");
        Assert.That(activeStatusResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var activeList = await activeStatusResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(activeList, Is.Not.Null);
            Assert.That(activeList!.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(activeList.Items.All(x => x.Status == InventoryItemStatus.Active), Is.True);
        });

        // Test status=Retired -> returns 1 retired item
        var retiredStatusResponse = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?status=Retired");
        Assert.That(retiredStatusResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var retiredList = await retiredStatusResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(retiredList, Is.Not.Null);
            Assert.That(retiredList!.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(retiredList.Items[0].Id, Is.EqualTo(item4!.Id));
        });

        // Test searchTerm="Beta" -> returns the 2 Beta Tool items
        var searchResponse = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?searchTerm=Beta");
        Assert.That(searchResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var searchList = await searchResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(searchList, Is.Not.Null);
            Assert.That(searchList!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(searchList.Items.All(x => x.ItemName == "Beta Tool"), Is.True);
        });

        // Test itemType=ConsumableMaterial -> returns 2 material items (item1 and item3)
        var materialFilterResponse = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?itemType=ConsumableMaterial");
        Assert.That(materialFilterResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var materialList = await materialFilterResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(materialList, Is.Not.Null);
            Assert.That(materialList!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(materialList.Items.All(x => x.ItemType == InventoryItemType.ConsumableMaterial), Is.True);
            Assert.That(materialList.Items.Select(x => x.Id), Does.Contain(item1!.Id));
            Assert.That(materialList.Items.Select(x => x.Id), Does.Contain(item3!.Id));
            Assert.That(materialList.Items.Select(x => x.Id), Does.Not.Contain(item2!.Id));
            Assert.That(materialList.Items.Select(x => x.Id), Does.Not.Contain(item4!.Id));
        });

        // Test itemType=ReusableTool -> returns 2 tool items (item2 and item4)
        var toolFilterResponse = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?itemType=ReusableTool");
        Assert.That(toolFilterResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var toolList = await toolFilterResponse.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(toolList, Is.Not.Null);
            Assert.That(toolList!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(toolList.Items.All(x => x.ItemType == InventoryItemType.ReusableTool), Is.True);
            Assert.That(toolList.Items.Select(x => x.Id), Does.Contain(item2!.Id));
            Assert.That(toolList.Items.Select(x => x.Id), Does.Contain(item4!.Id));
            Assert.That(toolList.Items.Select(x => x.Id), Does.Not.Contain(item1!.Id));
            Assert.That(toolList.Items.Select(x => x.Id), Does.Not.Contain(item3!.Id));
        });

        // Test pagination traversal and stable ordering:
        // Expected order:
        // 1. "Alpha Item" (item1)
        // 2. "Beta Tool" with smaller SqlGuid (SQL Server uniqueidentifier byte order)
        // 3. "Beta Tool" with larger SqlGuid
        // 4. "Gamma Retired" (item4)
        var sqlGuidCompare = new SqlGuid(item2!.Id).CompareTo(new SqlGuid(item3!.Id));
        var betaFirst = sqlGuidCompare < 0 ? item2 : item3;
        var betaSecond = sqlGuidCompare < 0 ? item3 : item2;

        // Page 1 of size 2
        var page1Response = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?pageNumber=1&pageSize=2");
        Assert.That(page1Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page1 = await page1Response.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(page1, Is.Not.Null);
            Assert.That(page1!.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(page1.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(page1.Metadata.TotalCount, Is.EqualTo(4));
            Assert.That(page1.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page1.Metadata.HasNextPage, Is.True);
            Assert.That(page1.Metadata.HasPreviousPage, Is.False);
            Assert.That(page1.Items, Has.Count.EqualTo(2));
            Assert.That(page1.Items[0].Id, Is.EqualTo(item1!.Id));
            Assert.That(page1.Items[1].Id, Is.EqualTo(betaFirst.Id));
        });

        // Page 2 of size 2
        var page2Response = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?pageNumber=2&pageSize=2");
        Assert.That(page2Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page2 = await page2Response.Content.ReadFromJsonAsync<PaginatedList<InventoryItemResponse>>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(page2, Is.Not.Null);
            Assert.That(page2!.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(page2.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(page2.Metadata.TotalCount, Is.EqualTo(4));
            Assert.That(page2.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page2.Metadata.HasNextPage, Is.False);
            Assert.That(page2.Metadata.HasPreviousPage, Is.True);
            Assert.That(page2.Items, Has.Count.EqualTo(2));
            Assert.That(page2.Items[0].Id, Is.EqualTo(betaSecond.Id));
            Assert.That(page2.Items[1].Id, Is.EqualTo(item4!.Id));
        });
    }

    [TestCase("pageNumber=0&pageSize=10")]
    [TestCase("pageNumber=1&pageSize=0")]
    [TestCase("pageNumber=1&pageSize=101")]
    [TestCase("itemType=InvalidType")]
    [TestCase("status=InvalidStatus")]
    [TestCase("pageNumber=99999999999999999999")]
    [TestCase("pageNumber=2147483647&pageSize=100")]
    public async Task GetPaged_WhenParametersInvalid_ShouldReturn400ProblemDetails(string query)
    {
        var (orchard, _, token, _) = await SeedOrchardAndUnitAsync($"VO-ERR-{Guid.NewGuid():N}"[..12], $"UN-{Guid.NewGuid():N}"[..8]);
        SetAuthorizationHeader(token);

        var response = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?{query}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetPaged_WhenPageOffsetOverflowsValid32BitInt_ShouldReturn400WithPageNumberOutOfRange()
    {
        var (orchard, _, token, _) = await SeedOrchardAndUnitAsync("VO-OFST-01", "UNIT-OF-01");
        SetAuthorizationHeader(token);

        var response = await _client.GetAsync($"/api/orchards/{orchard.Id}/inventory-items?pageNumber={int.MaxValue}&pageSize=100");
        await AssertValidationErrorAsync(
            response,
            "pageNumber",
            CommonValidationCodes.PageNumberOutOfRange);
    }
}
