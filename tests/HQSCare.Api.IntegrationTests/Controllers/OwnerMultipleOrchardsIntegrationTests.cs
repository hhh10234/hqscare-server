using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Users;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class OwnerMultipleOrchardsIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void SetUp() => _factory = new CustomWebApplicationFactory();

    [OneTimeTearDown]
    public void TearDown() => _factory.Dispose();

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task ProfileAndOwnerDetail_ReportCountAndOnlyUnambiguousSingularMetadata(int count)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var owner = await SeedOwnerAsync(db, count);
        var queries = scope.ServiceProvider.GetRequiredService<IUserQueries>();

        var profile = await queries.GetProfileAsync(owner.Id);
        var detail = await queries.GetOrchardOwnerByIdAsync(owner.Id);

        Assert.That(profile, Is.Not.Null);
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(profile!.OrchardCount, Is.EqualTo(count));
            Assert.That(detail!.OrchardCount, Is.EqualTo(count));
            Assert.That(profile.OrchardId.HasValue, Is.EqualTo(count == 1));
            Assert.That(detail.OrchardId.HasValue, Is.EqualTo(count == 1));
            Assert.That(profile.OrchardName is not null, Is.EqualTo(count == 1));
            Assert.That(detail.OrchardName is not null, Is.EqualTo(count == 1));
            Assert.That(profile.OrchardAddress is not null, Is.EqualTo(count == 1));
            Assert.That(detail.OrchardAddress is not null, Is.EqualTo(count == 1));
        });
    }

    [Test]
    public async Task OwnerPagination_DoesNotDuplicateAccountsAndAvailableIncludesAssignedOwners()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var owner = await SeedOwnerAsync(db, 2);
        var queries = scope.ServiceProvider.GetRequiredService<IUserQueries>();
        var expectedCount = await db.Users.CountAsync(u => u.Role == Roles.OrchardOwner && !u.IsDeleted);
        var pages = (expectedCount + 6) / 7;
        var ids = new List<Guid>();
        for (var pageNumber = 1; pageNumber <= pages; pageNumber++)
        {
            var page = await queries.GetOrchardOwnersPagedAsync(pageNumber, 7);
            Assert.That(page.Metadata.TotalCount, Is.EqualTo(expectedCount));
            ids.AddRange(page.Items.Select(i => i.Id));
        }

        Assert.Multiple(() =>
        {
            Assert.That(ids, Has.Count.EqualTo(expectedCount));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(expectedCount));
            Assert.That(ids.Count(id => id == owner.Id), Is.EqualTo(1));
        });

        var eligible = new List<Guid>();
        var first = await queries.GetOrchardOwnersPagedAsync(1, 7, availableOnly: true);
        eligible.AddRange(first.Items.Select(i => i.Id));
        for (var number = 2; number <= first.Metadata.TotalPages; number++)
        {
            var page = await queries.GetOrchardOwnersPagedAsync(number, 7, availableOnly: true);
            eligible.AddRange(page.Items.Select(i => i.Id));
        }

        Assert.That(eligible, Does.Contain(owner.Id));
    }

    [Test]
    public async Task OwnedList_IsPagedAndOwnerScopedIncludingInactiveOrchards()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var owner = await SeedOwnerAsync(db, 2);
        await SeedOwnerAsync(db, 1);
        var orchards = await db.MemberOrchards.Where(o => o.OwnerId == owner.Id).OrderBy(o => o.OrchardName).ToListAsync();
        orchards[1].Deactivate("Not currently producing.");
        await db.SaveChangesAsync();
        var queries = scope.ServiceProvider.GetRequiredService<IMemberOrchardQueries>();

        var first = await queries.GetOwnedPagedAsync(owner.Id, 1, 1, null);
        var second = await queries.GetOwnedPagedAsync(owner.Id, 2, 1, null);
        var search = await queries.GetOwnedPagedAsync(owner.Id, 1, 20, orchards[1].OrchardName);

        Assert.Multiple(() =>
        {
            Assert.That(first.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(second.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(first.Items.Single().Id, Is.EqualTo(orchards[0].Id));
            Assert.That(second.Items.Single().Id, Is.EqualTo(orchards[1].Id));
            Assert.That(second.Items.Single().Status, Is.EqualTo(orchards[1].Status));
            Assert.That(first.Items.Single().HasBoundary, Is.False);
            Assert.That(search.Items.Select(i => i.Id), Is.EqualTo((Guid[])[orchards[1].Id]));
        });
    }

    [Test]
    public async Task MapAndDashboard_WithTwoOrchards_RequireSelectionAndMaskForeignTargets()
    {
        using var client = _factory.CreateClient();
        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid firstId;
        Guid foreignId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var first = AddOrchard(db, ownerId, "A");
            AddOrchard(db, ownerId, "B");
            await db.SaveChangesAsync();
            firstId = first.Id;
            var foreignOwner = await SeedOwnerAsync(db, 1);
            foreignId = await db.MemberOrchards.Where(o => o.OwnerId == foreignOwner.Id).Select(o => o.Id).SingleAsync();
        }

        var routes = new[]
        {
            "/api/orchardmap",
            "/api/orchardmap/search?searchTerm=ROW",
            "/api/dashboards/orchard-operational",
            "/api/dashboards/orchard-operational/indicators/DueCare"
        };
        foreach (var route in routes)
        {
            using var ambiguous = await client.GetAsync(route);
            Assert.That(ambiguous.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), route);
            using var problem = JsonDocument.Parse(await ambiguous.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.SelectionRequired"));
            var separator = route.Contains('?', StringComparison.Ordinal) ? '&' : '?';
            using var selected = await client.GetAsync($"{route}{separator}orchardId={firstId}");
            Assert.That(selected.StatusCode, Is.EqualTo(HttpStatusCode.OK), route);
            using var missing = await client.GetAsync($"{route}{separator}orchardId={Guid.NewGuid()}");
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), route);
            using var foreign = await client.GetAsync($"{route}{separator}orchardId={foreignId}");
            Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), route);
            using var foreignProblem = JsonDocument.Parse(await foreign.Content.ReadAsStringAsync());
            using var missingProblem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
            Assert.That(foreignProblem.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(missingProblem.RootElement.GetProperty("errorCode").GetString()), route);
            using var empty = await client.GetAsync($"{route}{separator}orchardId={Guid.Empty}");
            Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), route);
        }

        using var mine = await client.GetAsync("/api/member-orchards/mine?pageSize=1");
        Assert.That(mine.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var page = JsonDocument.Parse(await mine.Content.ReadAsStringAsync());
        Assert.That(page.RootElement.GetProperty("metadata").GetProperty("totalCount").GetInt32(), Is.EqualTo(2));
        Assert.That(page.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task LegacyReads_RefuseTiedFirstSavesOrMissingBoundaryHistory(bool tied)
    {
        using var client = _factory.CreateClient();
        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var first = AddOrchard(db, ownerId, "A");
            var second = AddOrchard(db, ownerId, "B");
            var now = DateTimeOffset.UtcNow;
            db.ChangeHistories.Add(ChangeHistory.Create("MemberOrchard", first.Id,
                "Update", "Boundary", null, "{}", null, ownerId, HQSCare.Domain.Enums.ActorType.User, now));
            if (tied)
            {
                db.ChangeHistories.Add(ChangeHistory.Create("MemberOrchard", second.Id,
                    "Update", "Boundary", null, "{}", null, ownerId, HQSCare.Domain.Enums.ActorType.User, now));
            }
            else
            {
                var geometry = new GeometryFactory(new PrecisionModel(), 4326);
                second.UpdateBoundary(geometry.CreatePolygon([
                    new Coordinate(-90, 25), new Coordinate(-89.99, 25), new Coordinate(-89.99, 25.01),
                    new Coordinate(-90, 25.01), new Coordinate(-90, 25)
                ]));
            }

            await db.SaveChangesAsync();
            var profile = await scope.ServiceProvider.GetRequiredService<IUserQueries>().GetProfileAsync(ownerId);
            Assert.That(profile!.OrchardId, Is.Null);
        }

        using var response = await client.GetAsync("/api/orchardmap");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.SelectionRequired"));
    }

    [Test]
    public async Task LegacyReads_UseFirstBoundaryNotNameOrLatestEdit_WhileExplicitTargetRemainsIndependent()
    {
        using var client = _factory.CreateClient();
        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid firstBoundaryId;
        Guid secondBoundaryId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var registeredFirst = AddOrchard(db, ownerId, "A registered first");
            var configuredFirst = AddOrchard(db, ownerId, "Z configured first");
            firstBoundaryId = configuredFirst.Id;
            secondBoundaryId = registeredFirst.Id;
            await db.SaveChangesAsync();
        }

        await SaveBoundaryAsync(client, firstBoundaryId, -81);
        await SaveBoundaryAsync(client, secondBoundaryId, -80);
        await SaveBoundaryAsync(client, firstBoundaryId, -81.001);
        using (var scope = _factory.Services.CreateScope())
        {
            var profile = await scope.ServiceProvider.GetRequiredService<IUserQueries>().GetProfileAsync(ownerId);
            Assert.That(profile!.OrchardId, Is.EqualTo(firstBoundaryId));
            Assert.That(profile.OrchardCount, Is.EqualTo(2));
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == firstBoundaryId &&
                h.ChangedFields == "Boundary" && h.OldValues == null), Is.EqualTo(1));
        }

        using var implicitMap = await client.GetAsync("/api/orchardmap");
        Assert.That(implicitMap.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var implicitJson = JsonDocument.Parse(await implicitMap.Content.ReadAsStringAsync());
        Assert.That(implicitJson.RootElement.GetProperty("orchardId").GetGuid(), Is.EqualTo(firstBoundaryId));
        using var explicitMap = await client.GetAsync($"/api/orchardmap?orchardId={secondBoundaryId}");
        Assert.That(explicitMap.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var explicitJson = JsonDocument.Parse(await explicitMap.Content.ReadAsStringAsync());
        Assert.That(explicitJson.RootElement.GetProperty("orchardId").GetGuid(), Is.EqualTo(secondBoundaryId));
        using var dashboard = await client.GetAsync("/api/dashboards/orchard-operational");
        Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var dashboardJson = JsonDocument.Parse(await dashboard.Content.ReadAsStringAsync());
        Assert.That(dashboardJson.RootElement.GetProperty("orchardId").GetGuid(), Is.EqualTo(firstBoundaryId));
    }

    [Test]
    public async Task ConfigureBoundary_SecondOrchardOfSameOwner_RejectsOverlapWithoutMutation()
    {
        using var client = _factory.CreateClient();
        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid secondId;
        var factory = new GeometryFactory(new PrecisionModel(), 4326);
        var polygon = factory.CreatePolygon([
            new Coordinate(-100, 30), new Coordinate(-99.99, 30), new Coordinate(-99.99, 30.01),
            new Coordinate(-100, 30.01), new Coordinate(-100, 30)
        ]);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var first = AddOrchard(db, ownerId, "Reserved");
            first.UpdateBoundary(polygon);
            var second = AddOrchard(db, ownerId, "Candidate");
            await db.SaveChangesAsync();
            secondId = second.Id;
        }

        var before = await client.GetFromJsonAsync<BoundaryResponse>($"/api/orchards/{secondId}/boundary");
        using var response = await client.PostAsJsonAsync($"/api/orchards/{secondId}/boundary", new
        {
            boundary = new
            {
                type = "Polygon",
                coordinates = (double[][][])
                [
                    [[-100, 30], [-99.99, 30], [-99.99, 30.01], [-100, 30.01], [-100, 30]]
                ]
            },
            rowVersion = before!.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await verifyDb.MemberOrchards.AsNoTracking().SingleAsync(o => o.Id == secondId);
        var historyCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == secondId);
        Assert.Multiple(() =>
        {
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.BoundaryOverlapsAnotherOrchard"));
            Assert.That(saved.Boundary, Is.Null);
            Assert.That(Convert.ToBase64String(saved.RowVersion), Is.EqualTo(before.RowVersion));
            Assert.That(historyCount, Is.Zero);
        });
    }

    [TestCase(null, HttpStatusCode.Unauthorized)]
    [TestCase(Roles.CooperativeRepresentative, HttpStatusCode.Forbidden)]
    public async Task OwnedList_RejectsAnonymousAndOtherRoles(string? role, HttpStatusCode expected)
    {
        using var client = _factory.CreateClient();
        if (role is not null)
        {
            var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(_factory, role);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.GetAsync("/api/member-orchards/mine");
        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    private static async Task SaveBoundaryAsync(HttpClient client, Guid orchardId, double longitude)
    {
        var before = await client.GetFromJsonAsync<BoundaryResponse>($"/api/orchards/{orchardId}/boundary");
        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/boundary", new
        {
            boundary = new
            {
                type = "Polygon",
                coordinates = (double[][][])
                [
                    [[longitude, 28], [longitude + 0.01, 28], [longitude + 0.01, 28.01],
                        [longitude, 28.01], [longitude, 28]]
                ]
            },
            rowVersion = before!.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private static async Task<User> SeedOwnerAsync(ApplicationDbContext db, int orchardCount)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var owner = User.Create($"multi_{suffix}", $"{suffix}@example.com", "test-hash", "Multi Orchard Owner", null, Roles.OrchardOwner);
        db.Users.Add(owner);
        for (var i = 0; i < orchardCount; i++)
        {
            AddOrchard(db, owner.Id, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        await db.SaveChangesAsync();
        return owner;
    }

    private static MemberOrchard AddOrchard(ApplicationDbContext db, Guid ownerId, string label)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var orchard = MemberOrchard.Create($"Multi {label} {suffix}", "Test Address", ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"MULTI_{suffix}".ToUpperInvariant());
        return orchard;
    }
}
