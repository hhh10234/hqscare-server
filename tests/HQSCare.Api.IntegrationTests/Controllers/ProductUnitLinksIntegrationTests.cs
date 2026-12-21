using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class ProductUnitLinksIntegrationTests
{
    private const string Units = "/api/units";
    private const string Products = "/api/input-products";
    private static readonly string[] RequiredRoleCodes =
    [
        "Unit.IsStockUnit.Required", "Unit.IsPurchaseUnit.Required", "Unit.IsDefaultPurchase.Required"
    ];
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void Start() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp() => _client = _factory.CreateClient();

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public void Stop() => _factory.Dispose();

    private async Task<T> ReadAsync<T>(string path) =>
        (await _client.GetFromJsonAsync<T>(path, Options))!;

    private async Task<Guid> CreateAsync(string route, object body)
    {
        using var response = await _client.PostAsJsonAsync(route, body, Options);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task UpdateAsync(string path, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await _client.PutAsJsonAsync(path, body, Options);
        Assert.That(response.StatusCode, Is.EqualTo(expected));
        if (expected == HttpStatusCode.Conflict)
        {
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        }
    }

    [Test]
    public async Task Catalog_TwoWayWrites_PreservesCompletePagesAndChecksBothVersions()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _client.GetAdminTokenAsync(_factory));
        var key = Guid.NewGuid().ToString("N");
        var code = $"CODE_{key.ToUpperInvariant()}";
        var name = $"B_{key}";
        var productName = $"Feed_{key}";
        await CreateAsync(Units, new CreateUnitRequest($"A_{key}", $"A_{key}", null));
        var product = await CreateAsync(Products, new { productName, category = "Feed", purchasePackage = "Bag" });
        var productPath = $"{Products}/{product}";
        var original = await ReadAsync<InputProductResponse>(productPath);
        Assert.That(original.UnitLinks, Is.Empty);
        var unit = await CreateAsync(Units, new CreateUnitRequest(code, name, null, [new(product, true, true, 1m, true)]));
        var other = await CreateAsync($"{Units}/by-name", new CreateUnitByNameRequest($"C_{key}", null,
            [new(product, false, false, null, false)]));
        var generated = await ReadAsync<UnitResponse>($"{Units}/{other}");
        Assert.That(generated.Code, Does.StartWith("UNIT_"));
        Assert.That(generated.InputProductLinks.Single().InputProductId, Is.EqualTo(product));
        var unitPath = $"{Units}/{unit}";
        var before = await ReadAsync<UnitResponse>(unitPath);
        var secondName = $"Seed_{key}";
        var second = await CreateAsync(Products, new CreateInputProductRequest(secondName, "Seed", "Box", null, null, null,
            UnitLinks: [new(unit, false, false, null, false)]));
        var detail = await ReadAsync<UnitResponse>(unitPath);
        var current = await ReadAsync<InputProductResponse>(productPath);
        var filter = $"?inputProductId={product}&searchTerm={key}&status=Active&pageSize=1";
        var page = await ReadAsync<PaginatedList<UnitResponse>>(Units + filter);
        var options = await ReadAsync<PaginatedList<UnitNameOptionResponse>>(Units + "/name-options" + filter);
        var next = await ReadAsync<PaginatedList<UnitNameOptionResponse>>(Units + "/name-options" + filter + "&pageNumber=2");
        var byCode = await ReadAsync<PaginatedList<UnitNameOptionResponse>>($"{Units}/name-options?searchTerm={code}");
        var products = await ReadAsync<PaginatedList<InputProductResponse>>($"{Products}?searchTerm={productName}");
        InputProductLinkResponse[] expected =
        [
            new(product, true, true, 1m, true, productName, MasterDataStatus.Active),
            new(second, false, false, null, false, secondName, MasterDataStatus.Active)
        ];
        UnitLinkResponse[] expectedUnitLinks =
        [
            new(unit, true, true, 1m, true, name, MasterDataStatus.Active),
            new(other, false, false, null, false, $"C_{key}", MasterDataStatus.Active)
        ];
        Assert.Multiple(() =>
        {
            Assert.That(detail.Code, Is.EqualTo(code));
            Assert.That(detail.RowVersion, Is.Not.EqualTo(before.RowVersion));
            Assert.That(current.RowVersion, Is.Not.EqualTo(original.RowVersion));
            Assert.That(detail.InputProductLinks, Is.EquivalentTo(expected));
            Assert.That(page.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(options.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(page.Items.Single().InputProductLinks, Is.EquivalentTo(expected));
            Assert.That(options.Items.Single().InputProductLinks, Is.EquivalentTo(expected));
            Assert.That(next.Items.Single().Id, Is.EqualTo(other));
            Assert.That(byCode.Items, Is.Empty);
            Assert.That(current.UnitLinks, Is.EquivalentTo(expectedUnitLinks));
            Assert.That(products.Items.Single().UnitLinks, Is.EquivalentTo(current.UnitLinks));
        });

        await UpdateAsync($"{unitPath}/status", new UpdateUnitStatusRequest(false, detail.RowVersion), HttpStatusCode.Conflict);
        await UpdateAsync($"{productPath}/status", new UpdateInputProductStatusRequest(false, current.RowVersion), HttpStatusCode.Conflict);
        var version = Uri.EscapeDataString(Convert.ToBase64String(current.RowVersion));
        using var delete = await _client.DeleteAsync($"{productPath}?rowVersion={version}");
        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await UpdateAsync(unitPath, new UpdateUnitRequest(name, null, before.RowVersion, []), HttpStatusCode.Conflict);
        var update = new UpdateInputProductRequest(productName, "Feed", "Bag", null, null, null, current.RowVersion);
        await UpdateAsync(productPath, update with { RowVersion = original.RowVersion, UnitLinks = [] }, HttpStatusCode.Conflict);
        await UpdateAsync(productPath, update);
        await UpdateAsync(unitPath, new { name, detail.RowVersion });
        await UpdateAsync(unitPath, new UpdateUnitRequest(name, null, detail.RowVersion, null));
        await UpdateAsync(productPath, new { productName, category = "Feed", purchasePackage = "Bag", current.RowVersion });
        Assert.That((await ReadAsync<InputProductResponse>(productPath)).UnitLinks, Is.EquivalentTo(current.UnitLinks));
        Assert.That((await ReadAsync<UnitResponse>(unitPath)).InputProductLinks, Is.EquivalentTo(expected));
        await UpdateAsync(productPath, update with { UnitLinks = [] });
        var clearedProduct = await ReadAsync<JsonElement>(productPath);
        Assert.That(clearedProduct.GetProperty("unitLinks").GetArrayLength(), Is.Zero);
        var remaining = await ReadAsync<UnitResponse>(unitPath);
        Assert.That(remaining.InputProductLinks.Single().InputProductId, Is.EqualTo(second));
        await UpdateAsync(unitPath, new UpdateUnitRequest(name, null, remaining.RowVersion, []));
        var clearedUnit = await ReadAsync<JsonElement>(unitPath);
        Assert.That(clearedUnit.GetProperty("inputProductLinks").GetArrayLength(), Is.Zero);
        Assert.That((await ReadAsync<InputProductResponse>($"{Products}/{second}")).UnitLinks, Is.Empty);
    }

    [Test]
    public async Task ReadAndWrite_AnonymousAndOwner_EnforcesCatalogPermissions()
    {
        using var anonymous = await _client.GetAsync(Units);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var owner = await _client.RegisterAndLoginUserAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Auth.AccessToken);
        foreach (var route in new[] { Units, Units + "/name-options", Products })
        {
            using var read = await _client.GetAsync(route == Products ? route : $"{route}?inputProductId={Guid.NewGuid()}");
            Assert.That(read.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        foreach (var route in new[] { Units, Units + "/by-name", Products })
        {
            using var write = await _client.PostAsJsonAsync(route, new { });
            Assert.That(write.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        foreach (var route in new[] { Units, Products })
        {
            var path = $"{route}/{Guid.NewGuid()}";
            using var missing = await _client.GetAsync(path);
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            await UpdateAsync(path, new { }, HttpStatusCode.Forbidden);
            await UpdateAsync($"{path}/status", new { }, HttpStatusCode.Forbidden);
        }

        using var delete = await _client.DeleteAsync($"{Products}/{Guid.NewGuid()}");
        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task CreateByName_MissingFlags_ReturnsIndexedValidationErrors()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _client.GetAdminTokenAsync(_factory));
        var body = new
        {
            name = $"Unit_{Guid.NewGuid():N}",
            inputProductLinks = new[] { new { inputProductId = Guid.NewGuid() } }
        };
        using var response = await _client.PostAsJsonAsync($"{Units}/by-name", body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var errors = problem.GetProperty("validationErrors").EnumerateArray().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(errors.Select(error => error.GetProperty("code").GetString()), Is.EquivalentTo(RequiredRoleCodes));
            Assert.That(errors.All(error => error.GetProperty("field").GetString()!
                .StartsWith("inputProductLinks[0].", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
    }
}
