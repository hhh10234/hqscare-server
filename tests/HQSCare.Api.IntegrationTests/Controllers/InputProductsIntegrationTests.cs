using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class InputProductsIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(TestJsonOptions.CaseInsensitive)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp() => _client = _factory.CreateClient();

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _factory.DisposeAsync();

    [TestCase("/api/input-products")]
    [TestCase("/api/input-products/10000000-0000-0000-0000-000000000001")]
    public async Task Anonymous_ShouldReturnUnauthorizedProblem(string route)
    {
        var response = await _client.GetAsync(route);
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [TestCase("/api/input-products")]
    [TestCase("/api/input-products/10000000-0000-0000-0000-000000000001")]
    public async Task UnsupportedRole_ShouldReturnForbiddenProblem(string route)
    {
        await AuthorizeAsync("ExternalSupplier");
        var response = await _client.GetAsync(route);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [TestCase(Roles.OrchardOwner)]
    [TestCase(Roles.CooperativeRepresentative)]
    public async Task AllowedRole_ShouldReadPersistedProduct(string role)
    {
        await AuthorizeAsync(role);
        var product = InputProduct.Create($"Product {Guid.NewGuid():N}", "Fertilizer", "25 kg bag", "Brand", "Manufacturer", "Nitrogen");
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.InputProducts.Add(product);
            await context.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/input-products/{product.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<InputProductDto>(JsonOptions);
        Assert.That(dto, Is.EqualTo(new InputProductDto(product.Id, product.ProductName, "Fertilizer", "25 kg bag",
            "Brand", "Manufacturer", "Nitrogen", MasterDataStatus.Active)));
    }

    [Test]
    public async Task MissingProduct_ShouldReturnNotFoundProblem()
    {
        await AuthorizeAsync(Roles.OrchardOwner);
        var response = await _client.GetAsync($"/api/input-products/{Guid.NewGuid()}");
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "InputProduct.NotFound");
    }

    [Test]
    public async Task List_ShouldFilterAndTraverseMoreThanTwentyProducts()
    {
        await AuthorizeAsync(Roles.CooperativeRepresentative);
        var category = $"Category-{Guid.NewGuid():N}";
        var activeIds = new HashSet<Guid>();
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 25; i++)
            {
                var product = InputProduct.Create("Matching product", category, "Bag", manufacturer: $"{category}-{i}");
                activeIds.Add(product.Id);
                context.InputProducts.Add(product);
            }

            var inactive = InputProduct.Create("Matching product", category, "Bag", manufacturer: $"{category}-inactive");
            Assert.That(inactive.Retire().IsSuccess, Is.True);
            context.InputProducts.Add(inactive);
            context.InputProducts.Add(InputProduct.Create("Unrelated product", category, "Bag", manufacturer: category));
            context.InputProducts.Add(InputProduct.Create("Matching product", "Other", "Bag", manufacturer: $"{category}-other-category"));
            await context.SaveChangesAsync();
        }

        var route = $"/api/input-products?category=%20{category}%20&searchTerm=%20Matching%20&status=Active&pageSize=20";
        var first = await _client.GetFromJsonAsync<PaginatedList<InputProductDto>>(route, JsonOptions);
        var second = await _client.GetFromJsonAsync<PaginatedList<InputProductDto>>($"{route}&pageNumber=2", JsonOptions);
        var repeated = await _client.GetFromJsonAsync<PaginatedList<InputProductDto>>(route, JsonOptions);
        Assert.That(first, Is.Not.Null);
        Assert.That(second, Is.Not.Null);
        Assert.That(repeated, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(first!.Metadata.TotalCount, Is.EqualTo(25));
            Assert.That(first.Items, Has.Count.EqualTo(20));
            Assert.That(first.Metadata.HasNextPage, Is.True);
            Assert.That(second!.Items, Has.Count.EqualTo(5));
            Assert.That(second.Metadata.HasNextPage, Is.False);
            Assert.That(first.Items.Select(p => p.Id).Concat(second.Items.Select(p => p.Id)), Is.EquivalentTo(activeIds));
            Assert.That(repeated!.Items.Select(p => p.Id), Is.EqualTo(first.Items.Select(p => p.Id)));
        });

        var inactivePage = await _client.GetFromJsonAsync<PaginatedList<InputProductDto>>(
            $"/api/input-products?category={category}&status=Inactive", JsonOptions);
        Assert.That(inactivePage, Is.Not.Null);
        Assert.That(inactivePage!.Items.Select(p => p.Status), Is.EqualTo(new[] { MasterDataStatus.Inactive }));
    }

    [TestCase("pageNumber=0")]
    [TestCase("pageSize=101")]
    [TestCase("pageNumber=2147483647&pageSize=100")]
    [TestCase("status=99")]
    public async Task InvalidQuery_ShouldReturnValidationProblem(string query)
    {
        await AuthorizeAsync(Roles.OrchardOwner);
        var response = await _client.GetAsync($"/api/input-products?{query}");
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
    }

    private async Task AuthorizeAsync(string role)
    {
        var auth = await _client.CreateAndLoginUserAsync(_factory, role);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(document.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        Assert.That(document.RootElement.GetProperty("traceId").GetString(), Is.Not.Empty);
    }
}
