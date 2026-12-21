using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;
using HQSCare.Application.Features.InputProducts.Contracts;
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
public class InputProductsIntegrationTests
{
    private const string Route = "/api/input-products";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private static readonly DateOnly CampaignDeadline = new(2099, 12, 31);
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp() => _client = _factory.CreateClient();

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    [Test]
    public async Task Categories_WhenAnonymous_ReturnsUnauthorized()
    {
        using var response = await _client.GetAsync($"{Route}/categories");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Categories_SharedAcrossProducts_FoldsWhitespaceAndCaseButKeepsAccents()
    {
        await AuthenticateAsync();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var label = $"Phân bón {suffix}";
        var other = $"Phan bon {suffix}";
        var first = await CreateAsync(NewCommand() with { Category = $"  Phân \t bón  {suffix}  " });
        var second = await CreateAsync(NewCommand() with { Category = $"PHÂN BÓN {suffix}" });
        await CreateAsync(NewCommand() with { Category = other });
        var options = await _client.GetFromJsonAsync<string[]>($"{Route}/categories");
        var encoded = Uri.EscapeDataString($" phân   BÓN {suffix} ");
        var page = await _client.GetFromJsonAsync<PaginatedList<InputProductResponse>>(
            $"{Route}?Category={encoded}", JsonOptions);
        Guid[] expectedIds = [first.Id, second.Id];
        Assert.Multiple(() =>
        {
            Assert.That(first.Category, Is.EqualTo(label));
            Assert.That(options!.Count(x => x.Equals(label, StringComparison.OrdinalIgnoreCase)), Is.EqualTo(1));
            Assert.That(options, Does.Contain(other));
            Assert.That(page!.Items.Select(x => x.Id), Is.EquivalentTo(expectedIds));
        });
    }

    private static CreateInputProductCommand NewCommand(string? manufacturer = null) =>
        new(
            $"Prod_{Guid.NewGuid():N}",
            $"Cat_{Guid.NewGuid():N}"[..20],
            $"Package_{Guid.NewGuid():N}"[..20],
            $"Brand_{Guid.NewGuid():N}"[..20],
            manufacturer ?? $"Maker_{Guid.NewGuid():N}"[..20],
            $"Active_{Guid.NewGuid():N}"[..30]);

    private async Task AuthenticateAsync()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<InputProductResponse> CreateAsync(CreateInputProductCommand command)
    {
        using var response = await _client.PostAsJsonAsync(Route, command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateInputProductResponse>();
        Assert.That(created, Is.Not.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"{Route}/{created!.Id}"));
        return await GetAsync(created.Id);
    }

    private async Task<InputProductResponse> GetAsync(Guid id)
    {
        using var response = await _client.GetAsync($"{Route}/{id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<InputProductResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));
        return detail;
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

    [Test]
    public async Task Create_WhenValid_Returns201WithLocationAndPersistsNormalizedValuesAndHistory()
    {
        await AuthenticateAsync();
        var productName = $"Product {Guid.NewGuid():N}";
        var category = $"Cat {Guid.NewGuid():N}"[..20];
        var purchasePackage = $"Bag {Guid.NewGuid():N}"[..20];
        var manufacturer = $"Maker {Guid.NewGuid():N}"[..20];
        var activeIngredient = $"Chemical {Guid.NewGuid():N}"[..30];

        var command = new CreateInputProductCommand(
            $"  {productName}  ",
            $"  {category}  ",
            $"  {purchasePackage}  ",
            "   ",
            $"  {manufacturer}  ",
            $"  {activeIngredient}  ");

        using var response = await _client.PostAsJsonAsync(Route, command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateInputProductResponse>();
        Assert.That(created, Is.Not.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"{Route}/{created!.Id}"));

        var detail = await GetAsync(created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(detail.ProductName, Is.EqualTo(productName));
            Assert.That(detail.Category, Is.EqualTo(category));
            Assert.That(detail.PurchasePackage, Is.EqualTo(purchasePackage));
            Assert.That(detail.Brand, Is.Null);
            Assert.That(detail.Manufacturer, Is.EqualTo(manufacturer));
            Assert.That(detail.ActiveIngredient, Is.EqualTo(activeIngredient));
            Assert.That(detail.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(detail.RowVersion, Has.Length.EqualTo(8));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == created.Id);
        var actor = await db.Users.SingleAsync(u => u.Username == _factory.SeedAdminUsername);
        Assert.Multiple(() =>
        {
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.EntityType, Is.EqualTo(nameof(InputProduct)));
            Assert.That(history.ChangedBy, Is.EqualTo(actor.Id));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Create_WhenNameAndManufacturerExistEvenIfInactive_Returns409(bool withManufacturer)
    {
        await AuthenticateAsync();
        var manufacturer = withManufacturer ? $"Maker_{Guid.NewGuid():N}"[..20] : null;
        var original = await CreateAsync(NewCommand(manufacturer) with { Manufacturer = manufacturer });

        using var retire = await _client.PutAsJsonAsync(
            $"{Route}/{original.Id}/status",
            new UpdateInputProductStatusRequest(false, original.RowVersion));
        Assert.That(retire.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var duplicateCommand = new CreateInputProductCommand(
            $" {original.ProductName} ",
            "Different Category",
            "Different Package",
            null,
            manufacturer is null ? null : $" {manufacturer} ",
            null);

        using var response = await _client.PostAsJsonAsync(Route, duplicateCommand);
        var detail = await AssertProblemAsync(response, HttpStatusCode.Conflict, "InputProduct.NameAlreadyExists");
        Assert.That(detail, Does.Contain(original.ProductName));
        if (manufacturer is not null)
        {
            Assert.That(detail, Does.Contain(manufacturer));
        }
    }

    [Test]
    public async Task Create_WhenSameNameHasDifferentManufacturer_Returns201()
    {
        await AuthenticateAsync();
        var name = $"SameName_{Guid.NewGuid():N}";
        var first = await CreateAsync(NewCommand($"Maker1_{Guid.NewGuid():N}"[..20]) with { ProductName = name });
        var secondCommand = NewCommand($"Maker2_{Guid.NewGuid():N}"[..20]) with { ProductName = name };

        using var response = await _client.PostAsJsonAsync(Route, secondCommand);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var second = await response.Content.ReadFromJsonAsync<CreateInputProductResponse>();
        Assert.That(second, Is.Not.Null);
        Assert.That(second!.Id, Is.Not.EqualTo(first.Id));
    }

    [Test]
    public async Task Update_WhenValid_ChangesFieldsAndRejectsStaleVersion()
    {
        await AuthenticateAsync();
        var original = await CreateAsync(NewCommand());
        var newName = $"Updated_{Guid.NewGuid():N}";
        var newCat = $"Cat_{Guid.NewGuid():N}"[..20];
        var newPackage = $"Pkg_{Guid.NewGuid():N}"[..20];
        var newBrand = $"Brand_{Guid.NewGuid():N}"[..20];
        var newMaker = $"Maker_{Guid.NewGuid():N}"[..20];
        var newActive = $"Active_{Guid.NewGuid():N}"[..30];

        using var updateResponse = await _client.PutAsJsonAsync(
            $"{Route}/{original.Id}",
            new UpdateInputProductRequest(
                newName,
                newCat,
                newPackage,
                newBrand,
                newMaker,
                newActive,
                original.RowVersion));
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var updated = await GetAsync(original.Id);
        Assert.Multiple(() =>
        {
            Assert.That(updated.ProductName, Is.EqualTo(newName));
            Assert.That(updated.Category, Is.EqualTo(newCat));
            Assert.That(updated.PurchasePackage, Is.EqualTo(newPackage));
            Assert.That(updated.Brand, Is.EqualTo(newBrand));
            Assert.That(updated.Manufacturer, Is.EqualTo(newMaker));
            Assert.That(updated.ActiveIngredient, Is.EqualTo(newActive));
            Assert.That(updated.RowVersion, Is.Not.EqualTo(original.RowVersion));
        });

        using var staleResponse = await _client.PutAsJsonAsync(
            $"{Route}/{original.Id}",
            new UpdateInputProductRequest(
                "Another Name",
                newCat,
                newPackage,
                null,
                null,
                null,
                original.RowVersion));
        await AssertProblemAsync(staleResponse, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
    }

    [Test]
    public async Task Update_WhenNameAndManufacturerBelongToAnother_Returns409AndKeepsData()
    {
        await AuthenticateAsync();
        var first = await CreateAsync(NewCommand());
        var second = await CreateAsync(NewCommand());

        using var duplicateResponse = await _client.PutAsJsonAsync(
            $"{Route}/{first.Id}",
            new UpdateInputProductRequest(
                second.ProductName,
                first.Category,
                first.PurchasePackage,
                first.Brand,
                second.Manufacturer,
                first.ActiveIngredient,
                first.RowVersion));

        var detail = await AssertProblemAsync(duplicateResponse, HttpStatusCode.Conflict, "InputProduct.NameAlreadyExists");
        Assert.That(detail, Does.Contain(second.ProductName));
        if (second.Manufacturer is not null)
        {
            Assert.That(detail, Does.Contain(second.Manufacturer));
        }

        var unchanged = await GetAsync(first.Id);
        Assert.That(unchanged.ProductName, Is.EqualTo(first.ProductName));
        Assert.That(unchanged.Manufacturer, Is.EqualTo(first.Manufacturer));
    }

    [Test]
    public async Task Status_WhenRetiredAndReactivated_TransitionsAndRejectsRepeat()
    {
        await AuthenticateAsync();
        var original = await CreateAsync(NewCommand());

        using var retireResponse = await _client.PutAsJsonAsync(
            $"{Route}/{original.Id}/status",
            new UpdateInputProductStatusRequest(false, original.RowVersion));
        Assert.That(retireResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var retired = await GetAsync(original.Id);
        Assert.That(retired.Status, Is.EqualTo(MasterDataStatus.Inactive));
        Assert.That(retired.RowVersion, Is.Not.EqualTo(original.RowVersion));

        using var repeatRetireResponse = await _client.PutAsJsonAsync(
            $"{Route}/{original.Id}/status",
            new UpdateInputProductStatusRequest(false, retired.RowVersion));
        await AssertProblemAsync(repeatRetireResponse, HttpStatusCode.Conflict, "InputProduct.AlreadyInactive");

        using var activateResponse = await _client.PutAsJsonAsync(
            $"{Route}/{original.Id}/status",
            new UpdateInputProductStatusRequest(true, retired.RowVersion));
        Assert.That(activateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var activated = await GetAsync(original.Id);
        Assert.That(activated.Status, Is.EqualTo(MasterDataStatus.Active));
        Assert.That(activated.RowVersion, Is.Not.EqualTo(retired.RowVersion));

        using var repeatActivateResponse = await _client.PutAsJsonAsync(
            $"{Route}/{original.Id}/status",
            new UpdateInputProductStatusRequest(true, activated.RowVersion));
        await AssertProblemAsync(repeatActivateResponse, HttpStatusCode.Conflict, "InputProduct.AlreadyActive");
    }

    [Test]
    public async Task Status_WhenRetired_KeepsExistingInventoryReference()
    {
        await AuthenticateAsync();
        var product = await CreateAsync(NewCommand());

        Guid inventoryItemId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchardLegacyCode = $"IP-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Input Product Orchard", "Test Address", 1000m);
            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], $"Kilogram {Guid.NewGuid():N}", "kg");
            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            db.Units.Add(unit);
            var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Mapped material", unit.Id, 50m, product.Id);
            Assert.That(item.IsSuccess, Is.True, "Test inventory item must be valid.");
            db.InventoryItems.Add(item.Value);
            await db.SaveChangesAsync();
            inventoryItemId = item.Value.Id;
        }

        using var retireResponse = await _client.PutAsJsonAsync(
            $"{Route}/{product.Id}/status",
            new UpdateInputProductStatusRequest(false, product.RowVersion));
        Assert.That(retireResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var itemInDb = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == inventoryItemId);
        Assert.That(itemInDb.InputProductId, Is.EqualTo(product.Id));
    }

    [Test]
    public async Task List_FiltersBySearchCategoryAndStatusWithPagination()
    {
        await AuthenticateAsync();
        var uniqueCategory = $"Cat-{Guid.NewGuid():N}"[..20];
        var mfgMarker = $"Mfg-{Guid.NewGuid():N}"[..15];

        var first = await CreateAsync(NewCommand() with
        {
            Category = uniqueCategory,
            Manufacturer = $"Maker_{mfgMarker}_A"
        });
        var second = await CreateAsync(NewCommand() with
        {
            Category = uniqueCategory,
            Manufacturer = $"OtherMaker_{Guid.NewGuid():N}"[..20]
        });
        var third = await CreateAsync(NewCommand() with
        {
            Category = uniqueCategory,
            Manufacturer = $"ThirdMaker_{Guid.NewGuid():N}"[..20]
        });

        using var retireThird = await _client.PutAsJsonAsync(
            $"{Route}/{third.Id}/status",
            new UpdateInputProductStatusRequest(false, third.RowVersion));
        Assert.That(retireThird.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var pageResponse = await _client.GetAsync(
            $"{Route}?category={uniqueCategory}&pageSize=2&pageNumber=1");
        Assert.That(pageResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await pageResponse.Content.ReadFromJsonAsync<PaginatedList<InputProductResponse>>(JsonOptions);
        Assert.That(page, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(page!.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page.Items, Has.Count.EqualTo(2));
            Assert.That(page.Metadata.HasNextPage, Is.True);
        });

        using var inactiveResponse = await _client.GetAsync(
            $"{Route}?category={uniqueCategory}&status=Inactive");
        Assert.That(inactiveResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var inactivePage = await inactiveResponse.Content.ReadFromJsonAsync<PaginatedList<InputProductResponse>>(JsonOptions);
        Assert.That(inactivePage, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(inactivePage!.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(inactivePage.Items.Single().Id, Is.EqualTo(third.Id));
        });

        using var searchResponse = await _client.GetAsync(
            $"{Route}?searchTerm={mfgMarker}");
        Assert.That(searchResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var searchPage = await searchResponse.Content.ReadFromJsonAsync<PaginatedList<InputProductResponse>>(JsonOptions);
        Assert.That(searchPage, Is.Not.Null);
        Assert.That(searchPage!.Items.Any(p => p.Id == first.Id), Is.True);
        Assert.That(searchPage.Items.Any(p => p.Id == second.Id), Is.False);
    }

    [Test]
    public async Task Delete_WhenNotUsed_Returns200RemovesProductAndRecordsHistory()
    {
        await AuthenticateAsync();
        var product = await CreateAsync(NewCommand());
        var base64Version = Uri.EscapeDataString(Convert.ToBase64String(product.RowVersion));

        using var deleteResponse = await _client.DeleteAsync($"{Route}/{product.Id}?rowVersion={base64Version}");
        Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var getResponse = await _client.GetAsync($"{Route}/{product.Id}");
        await AssertProblemAsync(getResponse, HttpStatusCode.NotFound, "InputProduct.NotFound");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking()
            .SingleOrDefaultAsync(h => h.EntityId == product.Id && h.Action == "Delete");
        Assert.That(history, Is.Not.Null);
        Assert.That(history!.EntityType, Is.EqualTo(nameof(InputProduct)));
    }

    [Test]
    public async Task Delete_WhenUsedByInventoryItem_Returns409InUseAndKeepsProduct()
    {
        await AuthenticateAsync();
        var product = await CreateAsync(NewCommand());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchardLegacyCode = $"IP-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Used Product Orchard", "Test Address", 1000m);
            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], $"Kilogram {Guid.NewGuid():N}", "kg");
            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            db.Units.Add(unit);
            var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Referenced material", unit.Id, 25m, product.Id);
            Assert.That(item.IsSuccess, Is.True);
            db.InventoryItems.Add(item.Value);
            await db.SaveChangesAsync();
        }

        var base64Version = Uri.EscapeDataString(Convert.ToBase64String(product.RowVersion));
        using var deleteResponse = await _client.DeleteAsync($"{Route}/{product.Id}?rowVersion={base64Version}");
        await AssertProblemAsync(deleteResponse, HttpStatusCode.Conflict, "InputProduct.InUse");

        using var getResponse = await _client.GetAsync($"{Route}/{product.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Delete_WhenUsedByCampaignItem_Returns409InUseAndKeepsProduct()
    {
        await AuthenticateAsync();
        var product = await CreateAsync(NewCommand());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], $"Unit {Guid.NewGuid():N}", "u");
            var campaignResult = InputCampaign.Create(
                $"Campaign {Guid.NewGuid():N}", InputCampaignMode.DemandCollection, "Supplier", CampaignDeadline);
            Assert.That(campaignResult.IsSuccess, Is.True, "Test campaign must be valid.");
            var campaign = campaignResult.Value;
            var itemResult = campaign.AddItem(product.Id, unit.Id, 1000m);
            Assert.That(itemResult.IsSuccess, Is.True);
            db.Units.Add(unit);
            db.InputCampaigns.Add(campaign);
            await db.SaveChangesAsync();
        }

        var base64Version = Uri.EscapeDataString(Convert.ToBase64String(product.RowVersion));
        using var deleteResponse = await _client.DeleteAsync($"{Route}/{product.Id}?rowVersion={base64Version}");
        await AssertProblemAsync(deleteResponse, HttpStatusCode.Conflict, "InputProduct.InUse");

        using var getResponse = await _client.GetAsync($"{Route}/{product.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Delete_WhenVersionStaleOrInvalid_ReturnsConflictOrBadRequest()
    {
        await AuthenticateAsync();
        var product = await CreateAsync(NewCommand());
        var originalVersion = product.RowVersion;

        using var updateResponse = await _client.PutAsJsonAsync(
            $"{Route}/{product.Id}",
            new UpdateInputProductRequest(
                $"Updated {Guid.NewGuid():N}",
                product.Category,
                product.PurchasePackage,
                product.Brand,
                product.Manufacturer,
                product.ActiveIngredient,
                originalVersion));
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var staleVersionBase64 = Uri.EscapeDataString(Convert.ToBase64String(originalVersion));
        using var staleDelete = await _client.DeleteAsync($"{Route}/{product.Id}?rowVersion={staleVersionBase64}");
        await AssertProblemAsync(staleDelete, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var invalidDelete = await _client.DeleteAsync($"{Route}/{product.Id}?rowVersion=abc");
        await AssertProblemAsync(invalidDelete, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var body = JsonDocument.Parse(await invalidDelete.Content.ReadAsStringAsync());
        var codes = body.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        Assert.That(codes, Does.Contain("InputProduct.RowVersion.InvalidFormat"));
    }

    [Test]
    public async Task OrchardOwner_CanReadButCannotWrite()
    {
        await AuthenticateAsync();
        var product = await CreateAsync(NewCommand());

        var user = await _client.RegisterAndLoginUserAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.Auth.AccessToken);

        using var listResponse = await _client.GetAsync(Route);
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var detailResponse = await _client.GetAsync($"{Route}/{product.Id}");
        Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var postResponse = await _client.PostAsJsonAsync(Route, NewCommand());
        Assert.That(postResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using var putResponse = await _client.PutAsJsonAsync(
            $"{Route}/{product.Id}",
            new UpdateInputProductRequest("Name", "Cat", "Pkg", null, null, null, product.RowVersion));
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using var statusResponse = await _client.PutAsJsonAsync(
            $"{Route}/{product.Id}/status",
            new UpdateInputProductStatusRequest(false, product.RowVersion));
        Assert.That(statusResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var base64 = Uri.EscapeDataString(Convert.ToBase64String(product.RowVersion));
        using var deleteResponse = await _client.DeleteAsync($"{Route}/{product.Id}?rowVersion={base64}");
        Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Anonymous_CannotReadOrWrite()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        using var listResponse = await _client.GetAsync(Route);
        using var createResponse = await _client.PostAsJsonAsync(Route, NewCommand());
        var base64 = Uri.EscapeDataString(Convert.ToBase64String(new byte[8]));
        using var deleteResponse = await _client.DeleteAsync($"{Route}/{Guid.NewGuid()}?rowVersion={base64}");

        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(createResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task MissingProduct_Returns404ForDetailUpdateStatusAndDelete()
    {
        await AuthenticateAsync();
        var id = Guid.NewGuid();

        using var detailResponse = await _client.GetAsync($"{Route}/{id}");
        using var updateResponse = await _client.PutAsJsonAsync(
            $"{Route}/{id}",
            new UpdateInputProductRequest("Name", "Cat", "Pkg", null, null, null, new byte[8]));
        using var statusResponse = await _client.PutAsJsonAsync(
            $"{Route}/{id}/status",
            new UpdateInputProductStatusRequest(false, new byte[8]));
        var base64 = Uri.EscapeDataString(Convert.ToBase64String(new byte[8]));
        using var deleteResponse = await _client.DeleteAsync($"{Route}/{id}?rowVersion={base64}");

        await AssertProblemAsync(detailResponse, HttpStatusCode.NotFound, "InputProduct.NotFound");
        await AssertProblemAsync(updateResponse, HttpStatusCode.NotFound, "InputProduct.NotFound");
        await AssertProblemAsync(statusResponse, HttpStatusCode.NotFound, "InputProduct.NotFound");
        await AssertProblemAsync(deleteResponse, HttpStatusCode.NotFound, "InputProduct.NotFound");
    }

    [Test]
    public async Task InvalidInput_ReturnsStableFieldCodes()
    {
        await AuthenticateAsync();
        using var response = await _client.PostAsJsonAsync(Route, new { });
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = body.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        string[] expectedCodes =
        [
            "InputProduct.ProductName.Required",
            "InputProduct.Category.Required",
            "InputProduct.PurchasePackage.Required"
        ];
        Assert.That(codes, Is.EquivalentTo(expectedCodes));
    }

    [Test]
    public async Task InvalidInput_OnCreateAndUpdate_PreservesOrderedValidationErrors()
    {
        await AuthenticateAsync();
        var invalidBody = new { preHarvestIntervalDays = -1, reEntryIntervalHours = -1 };
        using var create = await _client.PostAsJsonAsync(Route, invalidBody);
        using var update = await _client.PutAsJsonAsync($"{Route}/{Guid.NewGuid()}", invalidBody);
        await AssertProblemAsync(create, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        await AssertProblemAsync(update, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        (string Field, string Code)[] common =
        [
            ("productName", "InputProduct.ProductName.Required"),
            ("category", "InputProduct.Category.Required"),
            ("purchasePackage", "InputProduct.PurchasePackage.Required"),
            ("preHarvestIntervalDays", "InputProduct.PreHarvestIntervalDays.Negative"),
            ("reEntryIntervalHours", "InputProduct.ReEntryIntervalHours.Negative")
        ];
        (string Field, string Code)[] expectedUpdate = [("rowVersion", "InputProduct.RowVersion.Required"), .. common];
        var createErrors = await ReadErrorsAsync(create);
        var updateErrors = await ReadErrorsAsync(update);

        Assert.Multiple(() =>
        {
            Assert.That(createErrors, Is.EqualTo(common));
            Assert.That(updateErrors, Is.EqualTo(expectedUpdate));
        });

        static async Task<(string? Field, string? Code)[]> ReadErrorsAsync(HttpResponseMessage response)
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("validationErrors").EnumerateArray()
                .Select(error => (error.GetProperty("field").GetString(), error.GetProperty("code").GetString()))
                .ToArray();
        }
    }

    [TestCase("create")]
    [TestCase("update")]
    [TestCase("status")]
    [TestCase("delete")]
    public async Task Writes_WhenHistoryFails_RollBackEntity(string action)
    {
        await AuthenticateAsync();
        var original = await CreateAsync(NewCommand());
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidHistoryRepository>())));
        using var client = factory.CreateClient();
        var token = await client.GetAdminTokenAsync(_factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var command = NewCommand();
        using var response = action switch
        {
            "create" => await client.PostAsJsonAsync(Route, command),
            "update" => await client.PutAsJsonAsync($"{Route}/{original.Id}",
                new UpdateInputProductRequest(
                    command.ProductName,
                    command.Category,
                    command.PurchasePackage,
                    command.Brand,
                    command.Manufacturer,
                    command.ActiveIngredient,
                    original.RowVersion)),
            "status" => await client.PutAsJsonAsync($"{Route}/{original.Id}/status",
                new UpdateInputProductStatusRequest(false, original.RowVersion)),
            _ => await client.DeleteAsync($"{Route}/{original.Id}?rowVersion={Uri.EscapeDataString(Convert.ToBase64String(original.RowVersion))}")
        };
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        var unchanged = await GetAsync(original.Id);
        Assert.That(unchanged.RowVersion, Is.EqualTo(original.RowVersion));
        Assert.That(unchanged.ProductName, Is.EqualTo(original.ProductName));
        Assert.That(unchanged.Status, Is.EqualTo(MasterDataStatus.Active));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.InputProducts.AnyAsync(p => p.ProductName == command.ProductName), Is.False);
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == original.Id), Is.EqualTo(1));
    }

    private sealed class InvalidHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalid = ChangeHistory.Create(history.EntityType, history.EntityId, history.Action,
                history.ChangedFields, history.OldValues, history.NewValues, history.Reason,
                Guid.NewGuid(), history.ActorType, history.ChangedAt);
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
