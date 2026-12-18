using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class MemberOrchardListIntegrationTests
{
    private const string Route = "/api/member-orchards";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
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
    public void OneTimeTearDown() => _factory.Dispose();

    private async Task AuthenticateAsync()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<PaginatedList<MemberOrchardDetailResponse>> GetPageAsync(string query)
    {
        using var response = await _client.GetAsync($"{Route}?{query}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await response.Content.ReadFromJsonAsync<PaginatedList<MemberOrchardDetailResponse>>(JsonOptions);
        Assert.That(page, Is.Not.Null);
        return page!;
    }

    [Test]
    public async Task List_WhenFiltered_PagesBothStatusesAndProjectsCurrentVersions()
    {
        await AuthenticateAsync();
        var marker = Guid.NewGuid().ToString("N");
        var firstLegacyCode = $"A_{marker}".Trim().ToUpperInvariant();
        var first = MemberOrchard.Create($"A {marker}", "Address", 100.1234m, "Contact");
        var secondLegacyCode = $"B_{marker}".Trim().ToUpperInvariant();
        var second = MemberOrchard.Create($"B {marker}", "Address");
        Assert.That(second.Deactivate("Suspended for testing").IsSuccess, Is.True);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.MemberOrchards.AddRangeAsync(first, second);
            db.Entry(first).SetLegacyCatalogCode("OrchardCode", firstLegacyCode);
            db.Entry(second).SetLegacyCatalogCode("OrchardCode", secondLegacyCode);
            await db.SaveChangesAsync();
        }

        var page = await GetPageAsync($"SearchTerm=%20{marker}%20&PageSize=1");
        var next = await GetPageAsync($"SearchTerm={marker}&PageSize=1&PageNumber=2");
        Assert.Multiple(() =>
        {
            Assert.That(page.Items.Single().Id, Is.EqualTo(first.Id));
            Assert.That(page.Items.Single().ApproximateArea, Is.EqualTo(100.1234m));
            Assert.That(page.Items.Single().ContactInformation, Is.EqualTo("Contact"));
            Assert.That(page.Items.Single().RowVersion, Is.EqualTo(first.RowVersion).And.Length.EqualTo(8));
            Assert.That(page.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(page.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page.Metadata.HasPreviousPage, Is.False);
            Assert.That(page.Metadata.HasNextPage, Is.True);
            Assert.That(next.Items.Single().Id, Is.EqualTo(second.Id));
            Assert.That(next.Metadata.HasPreviousPage, Is.True);
            Assert.That(next.Metadata.HasNextPage, Is.False);
        });

        var active = await GetPageAsync($"SearchTerm={marker}&Status=Active");
        var inactive = await GetPageAsync($"SearchTerm={marker}&Status=Inactive");
        var codeOnly = await GetPageAsync($"SearchTerm={firstLegacyCode}");
        Assert.That(active.Items.Single().Id, Is.EqualTo(first.Id));
        Assert.That(inactive.Items.Single().Id, Is.EqualTo(second.Id));
        Assert.That(codeOnly.Items, Is.Empty);
        Assert.That(codeOnly.Metadata.TotalCount, Is.Zero);
        var beyond = await GetPageAsync($"SearchTerm={marker}&PageNumber=2");
        Assert.That(beyond.Items, Is.Empty);
        Assert.That(beyond.Metadata.TotalCount, Is.EqualTo(2));
    }

    [Test]
    public async Task List_WhenNamesMatch_UsesIdToKeepPagesStable()
    {
        await AuthenticateAsync();
        var marker = Guid.NewGuid().ToString("N");
        var firstLegacyCode = $"A_{marker}".Trim().ToUpperInvariant();
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        var first = MemberOrchard.Create($"Anchor {marker}", "Address");
#else
        var first = MemberOrchard.Create(marker, "Address");
#endif
        var secondLegacyCode = $"B_{marker}".Trim().ToUpperInvariant();
        List<Guid> expectedOrder;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
            var ct = TestContext.CurrentContext.CancellationToken;
            db.MemberOrchards.Add(first);
            db.Entry(first).SetLegacyCatalogCode("OrchardCode", firstLegacyCode);
            await db.SaveChangesAsync(ct);
            var tiedName = await LegacyCatalogSeedExtensions.FindDisplayNameTieAsync(db, first, ct);
            var second = MemberOrchard.Create(tiedName, "Address");
            db.MemberOrchards.Add(second);
#else
            var second = MemberOrchard.Create(marker, "Address");
            await db.MemberOrchards.AddRangeAsync(first, second);
            db.Entry(first).SetLegacyCatalogCode("OrchardCode", firstLegacyCode);
#endif
            db.Entry(second).SetLegacyCatalogCode("OrchardCode", secondLegacyCode);
            await db.SaveChangesAsync();
            expectedOrder = await db.MemberOrchards.Where(orchard => orchard.Id == first.Id || orchard.Id == second.Id)
                .OrderBy(orchard => orchard.Id).Select(orchard => orchard.Id).ToListAsync();
        }

        var complete = await GetPageAsync($"SearchTerm={marker}");
        var page = await GetPageAsync($"SearchTerm={marker}&PageSize=1");
        var next = await GetPageAsync($"SearchTerm={marker}&PageSize=1&PageNumber=2");
        var repeated = await GetPageAsync($"SearchTerm={marker}&PageSize=1");
        Assert.That(complete.Items, Has.Count.EqualTo(2));
        Assert.That(complete.Items.Select(orchard => orchard.Id), Is.EqualTo(expectedOrder));
        Assert.That(page.Items.Single().Id, Is.EqualTo(complete.Items[0].Id));
        Assert.That(next.Items.Single().Id, Is.EqualTo(complete.Items[1].Id));
        Assert.That(repeated.Items.Single().Id, Is.EqualTo(page.Items.Single().Id));
        Assert.That(next.Items.Single().Id, Is.Not.EqualTo(page.Items.Single().Id));
    }

    [Test]
    public async Task List_WhenNoMatches_ReturnsEmptyPageWithDefaults()
    {
        await AuthenticateAsync();
        var page = await GetPageAsync($"SearchTerm={Guid.NewGuid():N}");
        Assert.That(page.Items, Is.Empty);
        Assert.That(page.Metadata, Is.EqualTo(new PaginationMetadata(1, 20, 0, 0, false, false)));
    }

    [TestCase("PageNumber=0", "Common.PageNumber.OutOfRange", "pageNumber")]
    [TestCase("PageSize=101", "Common.PageSize.OutOfRange", "pageSize")]
    [TestCase("PageNumber=21474838&PageSize=100", "Common.PageNumber.OutOfRange", "pageNumber")]
    [TestCase("Status=999", "Common.InvalidInputType", "status")]
    [TestCase("Status=Unknown", "Common.InvalidInputType", "status")]
    public async Task List_WhenQueryInvalid_ReturnsValidationProblem(string query, string code, string field)
    {
        await AuthenticateAsync();
        using var response = await _client.GetAsync($"{Route}?{query}");
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("validationErrors").EnumerateArray().Any(e =>
            e.GetProperty("code").GetString() == code && e.GetProperty("field").GetString() == field), Is.True);
    }

    [Test]
    public async Task List_WhenAnonymous_ReturnsUnauthorizedProblem()
    {
        using var response = await _client.GetAsync(Route);
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task List_WhenOrchardOwner_ReturnsForbiddenProblem()
    {
        var user = await _client.CreateAndLoginUserAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.Token);
        using var response = await _client.GetAsync(Route);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        Assert.That(body.RootElement.GetProperty("traceId").GetString(), Has.Length.EqualTo(32));
    }
}
