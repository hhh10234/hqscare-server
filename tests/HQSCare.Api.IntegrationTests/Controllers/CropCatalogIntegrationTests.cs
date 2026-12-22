using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropCatalog;
using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class CropCatalogIntegrationTests
{
    private const string Types = "/api/crop-catalog/fruit-types";
    private const string Varieties = "/api/crop-catalog/varieties";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private CropCatalogTestFactory _factory = null!;
    private FakeTimeProvider _clock = null!;
    private HttpClient _representative = null!;
    private VarietyPageSqlObserver _sql = null!;

    [SetUp]
    public async Task SetUp()
    {
        _clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        _sql = new VarietyPageSqlObserver();
        _factory = new CropCatalogTestFactory(_clock, _sql);
        _representative = _factory.CreateClient();
        await LoginRepresentativeAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        _representative.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task GetFruitTypes_PagesFilteredParentsAndFindsVarietyOutsideFirstBatch()
    {
        var marker = Guid.NewGuid().ToString("N");
        var parents = new List<Guid>();
        for (var index = 0; index < 13; index++)
        {
            parents.Add(await CreateTypeAsync($"{marker} {index:D2}"));
        }

        var group = parents[^1];
        for (var index = 0; index < 20; index++)
        {
            await CreateVarietyAsync(group, $"A {index:D2}");
        }

        var matchingName = $"Z {Guid.NewGuid():N}";
        var matchingId = await CreateVarietyAsync(group, matchingName);

        var first = await ReadAsync<PaginatedList<CropCatalogFruitTypeResponse>>(
            _representative, $"{Types}?SearchTerm={marker}");
        var second = await ReadAsync<PaginatedList<CropCatalogFruitTypeResponse>>(
            _representative, $"{Types}?SearchTerm={marker}&PageNumber=2&PageSize=12");
        var unfilteredVarieties = await ReadAsync<CropCatalogVarietyPageResponse>(
            _representative, $"{Varieties}?FruitTypeId={group}");
        var matched = await ReadAsync<PaginatedList<CropCatalogFruitTypeResponse>>(
            _representative, $"{Types}?SearchTerm={Uri.EscapeDataString(matchingName)}");
        var matchedVarieties = await ReadAsync<CropCatalogVarietyPageResponse>(
            _representative, $"{Varieties}?FruitTypeId={group}&SearchTerm={Uri.EscapeDataString(matchingName)}");

        Assert.Multiple(() =>
        {
            Assert.That(first.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(first.Metadata.PageSize, Is.EqualTo(12));
            Assert.That(first.Metadata.TotalCount, Is.EqualTo(13));
            Assert.That(first.Items.Select(item => item.Id), Is.EqualTo(parents.Take(12)));
            Assert.That(first.Items.All(item => item.VarietyCount == 0 && !item.HasMatchingVarieties), Is.True);
            Assert.That(second.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(second.Items.Single().Id, Is.EqualTo(group));
            Assert.That(second.Items.Single().VarietyCount, Is.EqualTo(21));
            Assert.That(unfilteredVarieties.Metadata.PageSize, Is.EqualTo(20));
            Assert.That(unfilteredVarieties.Items.Select(item => item.Id), Does.Not.Contain(matchingId));
            Assert.That(matched.Items.Single().Id, Is.EqualTo(group));
            Assert.That(matched.Items.Single().VarietyCount, Is.EqualTo(21));
            Assert.That(matched.Items.Single().HasMatchingVarieties, Is.True);
            Assert.That(matchedVarieties.Items.Single().Id, Is.EqualTo(matchingId));
            Assert.That(matchedVarieties.Metadata.NextCursor, Is.Null);
        });
    }

    [Test]
    public async Task GetCatalog_StatusAndLegacyFilterScope_UseTheMatchingEntity()
    {
        var marker = Guid.NewGuid().ToString("N");
        var type = await CreateTypeAsync($"Parent {marker}");
        var active = await CreateVarietyAsync(type, $"A {marker}");
        var inactive = await CreateVarietyAsync(type, $"B {marker}");
        var empty = await CreateTypeAsync($"Empty {marker}");
        var variety = await ReadAsync<VarietyResponse>(_representative, $"/api/varieties/{inactive}");
        using var update = await _representative.PutAsJsonAsync(
            $"/api/varieties/{inactive}/status", new { IsActive = false, variety.RowVersion });
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var query = $"SearchTerm={marker}&Status=Inactive";
        var combined = await ReadAsync<PaginatedList<CropCatalogFruitTypeResponse>>(_representative, $"{Types}?{query}");
        var typeOnly = await ReadAsync<PaginatedList<CropCatalogFruitTypeResponse>>(
            _representative, $"{Types}?{query}&FilterScope=FruitType");
        var varietyOnly = await ReadAsync<PaginatedList<CropCatalogFruitTypeResponse>>(
            _representative, $"{Types}?{query}&FilterScope=Variety");
        var byOtherId = await ReadAsync<PaginatedList<CropCatalogFruitTypeResponse>>(
            _representative, $"{Types}?{query}&FruitTypeId={empty}");
        var scopedChildren = await ReadAsync<CropCatalogVarietyPageResponse>(
            _representative, $"{Varieties}?FruitTypeId={type}&SearchTerm=Parent%20{marker}&Status=Active&FilterScope=FruitType");
        var matchedChildren = await ReadAsync<CropCatalogVarietyPageResponse>(
            _representative, $"{Varieties}?FruitTypeId={type}&{query}&FilterScope=Variety");

        Assert.Multiple(() =>
        {
            Assert.That(combined.Items.Single().Id, Is.EqualTo(type));
            Assert.That(combined.Items.Single().Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(combined.Items.Single().VarietyCount, Is.EqualTo(2));
            Assert.That(combined.Items.Single().HasMatchingVarieties, Is.True);
            Assert.That(typeOnly.Items, Is.Empty);
            Assert.That(varietyOnly.Items.Single().Id, Is.EqualTo(type));
            Assert.That(byOtherId.Items, Is.Empty);
            Assert.That(scopedChildren.Items.Select(item => item.Id), Is.EqualTo(new[] { active, inactive }));
            Assert.That(matchedChildren.Items.Single().Id, Is.EqualTo(inactive));
            Assert.That(matchedChildren.Items.Single().Status, Is.EqualTo(MasterDataStatus.Inactive));
        });
    }

    [Test]
    public async Task GetVarieties_ContinuesEachGroupPastItsOriginalSortKeyAndRejectsForeignCursors()
    {
        var groupA = await CreateTypeAsync($"Group A {Guid.NewGuid():N}");
        var groupB = await CreateTypeAsync($"Group B {Guid.NewGuid():N}");
        var firstA = await CreateVarietyAsync(groupA, "A sample");
        var secondA = await CreateVarietyAsync(groupA, "B sample");
        var firstB = await CreateVarietyAsync(groupB, "A sample");
        var secondB = await CreateVarietyAsync(groupB, "B sample");
        var pathA = $"{Varieties}?FruitTypeId={groupA}&SearchTerm=sample&Status=Active&PageSize=1";
        var pathB = $"{Varieties}?FruitTypeId={groupB}&SearchTerm=sample&Status=Active&PageSize=1";
        var pageA = await ReadAsync<CropCatalogVarietyPageResponse>(_representative, pathA);
        var pageB = await ReadAsync<CropCatalogVarietyPageResponse>(_representative, pathB);
        Assert.Multiple(() =>
        {
            Assert.That(pageA.Items.Single().Id, Is.EqualTo(firstA));
            Assert.That(pageB.Items.Single().Id, Is.EqualTo(firstB));
            Assert.That(pageA.Metadata.HasNextPage, Is.True);
            Assert.That(pageB.Metadata.HasNextPage, Is.True);
            Assert.That(pageA.Metadata.NextCursor, Is.Not.Null.And.Not.EqualTo(pageB.Metadata.NextCursor));
        });

        var current = await ReadAsync<VarietyResponse>(_representative, $"/api/varieties/{firstA}");
        using var update = await _representative.PutAsJsonAsync(
            $"/api/varieties/{firstA}/status", new { IsActive = false, current.RowVersion });
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var cursorA = Uri.EscapeDataString(pageA.Metadata.NextCursor!);
        var cursorB = Uri.EscapeDataString(pageB.Metadata.NextCursor!);
        _sql.Commands.Clear();
        var lastA = await ReadAsync<CropCatalogVarietyPageResponse>(_representative, $"{pathA}&Cursor={cursorA}");
        var pageSql = _sql.Commands.Single();
        Assert.Multiple(() =>
        {
            Assert.That(pageSql, Does.Contain("SELECT TOP"));
            Assert.That(pageSql, Does.Contain("ORDER BY [v].[Name], [v].[Id]"));
            Assert.That(pageSql, Does.Contain("[v].[Name] >"));
            Assert.That(pageSql, Does.Contain("[v].[Id] >"));
            Assert.That(pageSql, Does.Not.Contain("OFFSET"));
        });
        var lastB = await ReadAsync<CropCatalogVarietyPageResponse>(_representative, $"{pathB}&Cursor={cursorB}");
        var unknown = await ReadAsync<CropCatalogVarietyPageResponse>(
            _representative, $"{Varieties}?FruitTypeId={Guid.NewGuid()}");
        Assert.Multiple(() =>
        {
            Assert.That(lastA.Items.Single().Id, Is.EqualTo(secondA));
            Assert.That(lastB.Items.Single().Id, Is.EqualTo(secondB));
            Assert.That(lastA.Metadata.HasNextPage, Is.False);
            Assert.That(lastA.Metadata.NextCursor, Is.Null);
            Assert.That(unknown.Items, Is.Empty);
            Assert.That(unknown.Metadata.NextCursor, Is.Null);
        });

        await AssertInvalidCursorAsync($"{pathB}&Cursor={cursorA}");
        await AssertInvalidCursorAsync($"{pathA}&FilterScope=Variety&Cursor={cursorA}");
        await AssertInvalidCursorAsync($"{pathA.Replace("Status=Active", "Status=Inactive")}&Cursor={cursorA}");
        await AssertInvalidCursorAsync($"{pathA.Replace("SearchTerm=sample", "SearchTerm=changed")}&Cursor={cursorA}");
        await AssertInvalidCursorAsync($"{pathA}&Cursor=not-a-token");
        await AssertInvalidCursorAsync($"{pathA}&Cursor=");
        var protection = _factory.Services.GetRequiredService<IDataProtectionProvider>();
        var issueClock = new FakeTimeProvider(_clock.GetUtcNow().AddHours(-24));
        var expired = new CropCatalogCursor(protection, issueClock).Encode(
            groupA, new CropCatalogFilter("sample", MasterDataStatus.Active, null),
            new CropCatalogPosition("A sample", firstA));
        await AssertInvalidCursorAsync($"{pathA}&Cursor={Uri.EscapeDataString(expired)}");
    }

    [Test]
    public async Task GetCatalog_PreservesReadRoleBoundary()
    {
        var type = await CreateTypeAsync($"Role check {Guid.NewGuid():N}");
        using var owner = _factory.CreateClient();
        var account = await owner.RegisterAndLoginUserAsync(_factory);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.Auth.AccessToken);
        using var otherRole = _factory.CreateClient();
        var other = await otherRole.CreateAndLoginUserAsync(_factory, "CatalogOtherRole");
        otherRole.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other.Token);
        using var anonymous = _factory.CreateClient();
        foreach (var path in new[] { $"{Types}?FruitTypeId={type}", $"{Varieties}?FruitTypeId={type}" })
        {
            using var allowed = await owner.GetAsync(path);
            using var denied = await anonymous.GetAsync(path);
            using var wrongRole = await otherRole.GetAsync(path);
            Assert.Multiple(() =>
            {
                Assert.That(allowed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
                Assert.That(wrongRole.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            });
        }

        using var forbidden = await owner.PostAsJsonAsync("/api/varieties", new { FruitTypeId = type, Name = "Forbidden" });
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private sealed class CropCatalogTestFactory(FakeTimeProvider clock, VarietyPageSqlObserver observer)
        : CustomWebApplicationFactory(timeProvider: clock)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(observer)));
        }
    }

    private sealed class VarietyPageSqlObserver : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [Varieties]", StringComparison.Ordinal) &&
                command.CommandText.Contains("ORDER BY", StringComparison.Ordinal))
            {
                Commands.Enqueue(command.CommandText);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
    private async Task LoginRepresentativeAsync()
    {
        var token = await _representative.GetAdminTokenAsync(_factory);
        _representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<Guid> CreateTypeAsync(string name)
    {
        using var response = await _representative.PostAsJsonAsync("/api/fruit-types", new { Name = name });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        return (await response.Content.ReadFromJsonAsync<CreateFruitTypeResponse>(JsonOptions))!.Id;
    }

    private async Task<Guid> CreateVarietyAsync(Guid fruitTypeId, string name)
    {
        using var response = await _representative.PostAsJsonAsync(
            "/api/varieties", new { FruitTypeId = fruitTypeId, Name = name });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        return (await response.Content.ReadFromJsonAsync<CreateVarietyResponse>(JsonOptions))!.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path.Split('?')[0]);
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }

    private async Task AssertInvalidCursorAsync(string path)
    {
        using var response = await _representative.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = document.RootElement.GetProperty("validationErrors").EnumerateArray().Single();
        Assert.Multiple(() =>
        {
            Assert.That(error.GetProperty("field").GetString(), Is.EqualTo("cursor"));
            Assert.That(error.GetProperty("code").GetString(), Is.EqualTo("CropCatalog.Cursor.InvalidValue"));
        });
    }
}
