using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OrchardOwnershipAndConcurrencyIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private static volatile bool _fixtureTainted;
    private static string? _fixtureTaintedReason;

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        if (_fixtureTainted)
        {
            Assert.Inconclusive($"FIXTURE TAINTED: {_fixtureTaintedReason}. Aborting test execution on this fixture to prevent data corruption.");
        }

        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client?.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private static Polygon CreateNtsPolygon(double minX, double minY, double maxX, double maxY) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    private static GeoJsonPolygonDto CreateGeoJsonPolygon(double minX, double minY, double maxX, double maxY) =>
        new(
            "Polygon",
            [
                [
                    [minX, minY],
                    [maxX, minY],
                    [maxX, maxY],
                    [minX, maxY],
                    [minX, minY]
                ]
            ]);

    private async Task<(HttpClient Client, MemberOrchard Orchard, Guid OwnerId)> SetupOwnerAndOrchardAsync(bool withBoundary = false)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardLegacyCode = $"VO_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create(
            $"Vườn {suffix}",
            "Bến Tre",
            approximateArea: 2000m,
            contactInformation: "0901234567",
            ownerId: ownerId);

        if (withBoundary)
        {
            orchard.UpdateBoundary(CreateNtsPolygon(105.70, 10.00, 105.80, 10.10));
        }

        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        await db.SaveChangesAsync();

        return (client, orchard, ownerId);
    }

    [Test]
    public async Task AnonymousRequest_ToAnySpatialEndpoint_Returns401Unauthorized()
    {
        // Arrange
        var unauthenticatedClient = _factory.CreateClient();
        var fakeOrchardId = Guid.NewGuid();
        var fakeZoneId = Guid.NewGuid();
        var fakeToken = Uri.EscapeDataString(Convert.ToBase64String(new byte[8]));

        var requests = new (HttpMethod Method, string Url, HttpContent? Content)[]
        {
            (HttpMethod.Get, $"/api/orchards/{fakeOrchardId}/boundary", null),
            (HttpMethod.Post, $"/api/orchards/{fakeOrchardId}/boundary", JsonContent.Create(new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.80, 10.10), fakeToken))),
            (HttpMethod.Get, $"/api/orchards/{fakeOrchardId}/zones", null),
            (HttpMethod.Post, $"/api/orchards/{fakeOrchardId}/zones", JsonContent.Create(new CreateZoneRequest("Khu 1", CreateGeoJsonPolygon(105.71, 10.01, 105.72, 10.02)))),
            (HttpMethod.Get, $"/api/orchards/{fakeOrchardId}/zones/{fakeZoneId}", null),
            (HttpMethod.Put, $"/api/orchards/{fakeOrchardId}/zones/{fakeZoneId}", JsonContent.Create(new UpdateZoneRequest("Khu 1 Sửa", CreateGeoJsonPolygon(105.71, 10.01, 105.72, 10.02), fakeToken))),
            (HttpMethod.Delete, $"/api/orchards/{fakeOrchardId}/zones/{fakeZoneId}?rowVersion={fakeToken}", null)
        };

        // Act & Assert
        foreach (var (method, url, content) in requests)
        {
            var message = new HttpRequestMessage(method, url) { Content = content };
            var response = await unauthenticatedClient.SendAsync(message);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), $"Endpoint {method} {url} should return 401 Unauthorized.");
        }
    }

    [Test]
    public async Task NonOrchardOwnerRole_ToAnySpatialEndpoint_Returns403Forbidden()
    {
        // Arrange
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var coopClient = _factory.CreateClient();
        coopClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var fakeOrchardId = Guid.NewGuid();
        var fakeZoneId = Guid.NewGuid();
        var fakeToken = Uri.EscapeDataString(Convert.ToBase64String(new byte[8]));

        var requests = new (HttpMethod Method, string Url, HttpContent? Content)[]
        {
            (HttpMethod.Get, $"/api/orchards/{fakeOrchardId}/boundary", null),
            (HttpMethod.Post, $"/api/orchards/{fakeOrchardId}/boundary", JsonContent.Create(new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.80, 10.10), fakeToken))),
            (HttpMethod.Get, $"/api/orchards/{fakeOrchardId}/zones", null),
            (HttpMethod.Post, $"/api/orchards/{fakeOrchardId}/zones", JsonContent.Create(new CreateZoneRequest("Khu 1", CreateGeoJsonPolygon(105.71, 10.01, 105.72, 10.02)))),
            (HttpMethod.Get, $"/api/orchards/{fakeOrchardId}/zones/{fakeZoneId}", null),
            (HttpMethod.Put, $"/api/orchards/{fakeOrchardId}/zones/{fakeZoneId}", JsonContent.Create(new UpdateZoneRequest("Khu 1 Sửa", CreateGeoJsonPolygon(105.71, 10.01, 105.72, 10.02), fakeToken))),
            (HttpMethod.Delete, $"/api/orchards/{fakeOrchardId}/zones/{fakeZoneId}?rowVersion={fakeToken}", null)
        };

        // Act & Assert
        foreach (var (method, url, content) in requests)
        {
            var message = new HttpRequestMessage(method, url) { Content = content };
            var response = await coopClient.SendAsync(message);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), $"Endpoint {method} {url} should return 403 Forbidden for non-owner.");
        }
    }

    [Test]
    public async Task OwnerA_AccessingOrchardB_Returns404NotFoundOnAllEndpoints()
    {
        // Arrange
        var (clientA, _, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (_, orchardB, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        Guid zoneBId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneBLegacyCode = "ZN-B01";
            var zoneB = Zone.Create(orchardB.Id, "Khu B1", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zoneB);
            db.Entry(zoneB).SetLegacyCatalogCode("ZoneCode", zoneBLegacyCode);
            await db.SaveChangesAsync();
            zoneBId = zoneB.Id;
        }

        var rawBase64Token = Convert.ToBase64String(new byte[8]);
        var queryToken = Uri.EscapeDataString(rawBase64Token);

        var requests = new (HttpMethod Method, string Url, HttpContent? Content)[]
        {
            (HttpMethod.Get, $"/api/orchards/{orchardB.Id}/boundary", null),
            (HttpMethod.Post, $"/api/orchards/{orchardB.Id}/boundary", JsonContent.Create(new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.80, 10.10), rawBase64Token))),
            (HttpMethod.Get, $"/api/orchards/{orchardB.Id}/zones", null),
            (HttpMethod.Post, $"/api/orchards/{orchardB.Id}/zones", JsonContent.Create(new CreateZoneRequest("Khu Xâm Nhập", CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03)))),
            (HttpMethod.Get, $"/api/orchards/{orchardB.Id}/zones/{zoneBId}", null),
            (HttpMethod.Put, $"/api/orchards/{orchardB.Id}/zones/{zoneBId}", JsonContent.Create(new UpdateZoneRequest("Sửa Khu B", CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04), rawBase64Token))),
            (HttpMethod.Delete, $"/api/orchards/{orchardB.Id}/zones/{zoneBId}?rowVersion={queryToken}", null)
        };

        // Act & Assert
        foreach (var (method, url, content) in requests)
        {
            var message = new HttpRequestMessage(method, url) { Content = content };
            var response = await clientA.SendAsync(message);
            var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), $"Endpoint {method} {url} should return 404 Not Found to prevent enumeration.");
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            });
        }
    }

    [Test]
    public async Task OwnerA_QueryingZoneOfAnotherOrchardUnderOrchardA_Returns404NotFound()
    {
        // Arrange
        var (clientA, orchardA, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (_, orchardB, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        Guid zoneBId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneBLegacyCode = "ZN-B02";
            var zoneB = Zone.Create(orchardB.Id, "Khu B2", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zoneB);
            db.Entry(zoneB).SetLegacyCatalogCode("ZoneCode", zoneBLegacyCode);
            await db.SaveChangesAsync();
            zoneBId = zoneB.Id;
        }

        var rawBase64Token = Convert.ToBase64String(new byte[8]);
        var queryToken = Uri.EscapeDataString(rawBase64Token);

        // Act & Assert
        var getResponse = await clientA.GetAsync($"/api/orchards/{orchardA.Id}/zones/{zoneBId}");
        var getProblem = await getResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(getProblem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.NotFoundCode));
        });

        var putResponse = await clientA.PutAsJsonAsync(
            $"/api/orchards/{orchardA.Id}/zones/{zoneBId}",
            new UpdateZoneRequest("Khu Lạ", CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04), rawBase64Token));
        var putProblem = await putResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(putProblem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.NotFoundCode));
        });

        var deleteResponse = await clientA.DeleteAsync($"/api/orchards/{orchardA.Id}/zones/{zoneBId}?rowVersion={queryToken}");
        var delProblem = await deleteResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(delProblem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task ConcurrentZoneCreation_WithOverlappingPolygons_PreservesTopologyAndExactlyOneSucceeds()
    {
        // Arrange
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client1 = _factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var client2 = _factory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        MemberOrchard orchard;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var orchardLegacyCode = $"VO_{suffix}".Trim().ToUpperInvariant();
            orchard = MemberOrchard.Create(
                $"Vườn Concurrency {suffix}",
                "Bến Tre",
                approximateArea: 5000m,
                contactInformation: "0901234567",
                ownerId: ownerId);
            orchard.UpdateBoundary(CreateNtsPolygon(105.70, 10.00, 105.80, 10.10));
            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            await db.SaveChangesAsync();
        }

        var req1 = new CreateZoneRequest("Khu Đồng Thời 1", CreateGeoJsonPolygon(105.71, 10.01, 105.75, 10.05));
        var req2 = new CreateZoneRequest("Khu Đồng Thời 2", CreateGeoJsonPolygon(105.73, 10.03, 105.77, 10.07));

        // Act - execute concurrently
        var task1 = client1.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", req1);
        var task2 = client2.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", req2);

        var responses = await Task.WhenAll(task1, task2);
        var statusCodes = responses.Select(r => r.StatusCode).ToList();

        using var assertScope = _factory.Services.CreateScope();
        var assertDb = assertScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedZones = await assertDb.Zones.Where(z => z.MemberOrchardId == orchard.Id).ToListAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Created), "Exactly one request should succeed with 201 Created.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The overlapping request should fail with 409 Conflict.");
            Assert.That(persistedZones.Count, Is.EqualTo(1), "Exactly one zone must be persisted, maintaining non-overlapping topology.");
        });
    }

    [Test]
    public async Task ConcurrentZoneUpdates_WithSameInitialRowVersion_ExactlyOneSucceedsAndOneReturns409()
    {
        // Arrange
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client1 = _factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var client2 = _factory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        MemberOrchard orchard;
        Zone zone;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var orchardLegacyCode = $"VO_{suffix}".Trim().ToUpperInvariant();
            orchard = MemberOrchard.Create(
                $"Vườn Concurrency {suffix}",
                "Bến Tre",
                approximateArea: 5000m,
                contactInformation: "0901234567",
                ownerId: ownerId);
            orchard.UpdateBoundary(CreateNtsPolygon(105.70, 10.00, 105.80, 10.10));
            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            await db.SaveChangesAsync();

            var zoneLegacyCode = "ZN-UPD";
            zone = Zone.Create(orchard.Id, "Khu Cần Cập Nhật", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
        }

        var getResponse = await client1.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
        var initialRowVersion = zoneDto!.RowVersion;

        var updateReq1 = new UpdateZoneRequest("Tên Luồng 1", CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04), initialRowVersion);
        var updateReq2 = new UpdateZoneRequest("Tên Luồng 2", CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04), initialRowVersion);

        // Act
        var task1 = client1.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}", updateReq1);
        var task2 = client2.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}", updateReq2);

        var responses = await Task.WhenAll(task1, task2);
        var statusCodes = responses.Select(r => r.StatusCode).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.OK), "One update should succeed with 200 OK.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The other update must fail with 409 Conflict due to stale RowVersion.");
        });
    }

    [Test]
    public async Task ConcurrentBoundaryShrinkAndZoneCreation_PreservesConsistency()
    {
        // Arrange
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client1 = _factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var client2 = _factory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        MemberOrchard orchard;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var orchardLegacyCode = $"VO_{suffix}".Trim().ToUpperInvariant();
            orchard = MemberOrchard.Create(
                $"Vườn Biên Concurrency {suffix}",
                "Bến Tre",
                approximateArea: 5000m,
                contactInformation: "0901234567",
                ownerId: ownerId);
            orchard.UpdateBoundary(CreateNtsPolygon(105.70, 10.00, 105.80, 10.10));
            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            await db.SaveChangesAsync();
        }

        var boundaryGet = await client1.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var boundaryDto = await boundaryGet.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

        // Shrink boundary to west half: 105.70 to 105.75
        var shrinkReq = new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.75, 10.10), boundaryDto!.RowVersion);
        // Create zone in east half: 105.76 to 105.79
        var zoneInEastReq = new CreateZoneRequest("Khu Phía Đông", CreateGeoJsonPolygon(105.76, 10.01, 105.79, 10.04));

        // Act
        var shrinkTask = client1.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", shrinkReq);
        var createZoneTask = client2.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", zoneInEastReq);

        var shrinkResponse = await shrinkTask;
        var createZoneResponse = await createZoneTask;

        var shrinkProblem = shrinkResponse.StatusCode != HttpStatusCode.OK
            ? await shrinkResponse.Content.ReadFromJsonAsync<JsonDocument>()
            : null;
        var createZoneProblem = createZoneResponse.StatusCode != HttpStatusCode.Created
            ? await createZoneResponse.Content.ReadFromJsonAsync<JsonDocument>()
            : null;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalOrchard = await verifyDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchard.Id);
        var finalZones = await verifyDb.Zones.AsNoTracking().Where(z => z.MemberOrchardId == orchard.Id).ToListAsync();
        var audits = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.ChangedBy == ownerId || h.EntityId == orchard.Id)
            .ToListAsync();

        // Assert
        Assert.Multiple(() =>
        {
            if (shrinkResponse.StatusCode == HttpStatusCode.OK)
            {
                // Branch A: Boundary shrink succeeded first; zone creation in east half rejected with 400 NotWithinOrchardBoundary
                Assert.That(createZoneResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), "Zone creation must fail because boundary shrank to west half first.");
                Assert.That(createZoneProblem, Is.Not.Null);
                Assert.That(createZoneProblem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary.Code));
                Assert.That(finalZones, Is.Empty, "Rejected zone creation must not persist zone in DB.");
                Assert.That(finalOrchard.Boundary!.EnvelopeInternal.MaxX, Is.EqualTo(105.75), "Boundary must be shrunk to west half with MaxX = 105.75.");
                Assert.That(audits.Any(a => a.EntityType == "MemberOrchard" && a.EntityId == orchard.Id && a.Action == "Update" && a.ChangedFields == "Boundary"), Is.True, "Boundary change must record MemberOrchard Update audit with ChangedFields = Boundary.");
                Assert.That(audits.Any(a => a.EntityType == "Zone"), Is.False, "Rejected zone creation must not write any audit record.");
            }
            else
            {
                // Branch B: Zone creation in east half succeeded first; boundary shrink to west half rejected with 400 ZonesOutsideBoundary
                Assert.That(shrinkResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), "Boundary shrink must fail because east zone was created first.");
                Assert.That(shrinkProblem, Is.Not.Null);
                Assert.That(shrinkProblem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code));
                Assert.That(createZoneResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
                Assert.That(finalZones, Has.Count.EqualTo(1), "East zone creation persisted successfully.");
                Assert.That(finalOrchard.Boundary!.EnvelopeInternal.MaxX, Is.EqualTo(105.80), "Original boundary must remain unchanged with MaxX = 105.80.");
                Assert.That(audits.Any(a => a.EntityType == "Zone" && a.EntityId == finalZones[0].Id && a.Action == "Create"), Is.True, "Created zone must record Zone Create audit.");
                Assert.That(audits.Any(a => a.EntityType == "MemberOrchard"), Is.False, "Rejected boundary shrink must not write any MemberOrchard audit record.");
            }
        });
    }

    [Test]
    public async Task ConcurrentZoneCorrection_WithSimulatedRowWriterUsingProtocol_EnforcesMutualExclusion()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-ROW-LOCK";
            var zone = Zone.Create(orchard.Id, "Khu Ban Đầu", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);

        // Client attempts to shrink zone polygon to 105.71..105.73 (which would exclude any row at longitude > 105.73)
        var updateRequest = new UpdateZoneRequest(
            "Khu Sửa Tên Sau Protocol Lock",
            CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.04),
            zoneDto!.RowVersion);

        // Act - Simulate concurrent Row writer participating in protocol Orchard_Spatial_{orchardId:N}
        var contenderSpidTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lockEntering = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lockEnteringTimestampTcs = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lockAcquired = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var contenderScopeDisposedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var contenderBeginFailedTcs = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var contenderScopeDisposeFailedTcs = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var contenderCts = new CancellationTokenSource();
        using var contentionFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpatialTransactionManager>();
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    return new ContentionObservingSpatialTransactionManager(
                        new SpatialTransactionManager(db),
                        db,
                        contenderSpidTcs,
                        lockEntering,
                        lockEnteringTimestampTcs,
                        lockAcquired,
                        contenderScopeDisposedTcs,
                        contenderBeginFailedTcs,
                        contenderScopeDisposeFailedTcs);
                });
            });
        });

        using var contentionClient = contentionFactory.CreateClient();
        contentionClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        var rowScope = _factory.Services.CreateScope();
        ApplicationDbContext? rowDb = null;
        ISpatialTransactionScope? txScope = null;

        var monitorScope = _factory.Services.CreateScope();
        ApplicationDbContext? monitorDb = null;

        Task<HttpResponseMessage>? putTask = null;
        Exception? originalException = null;
        var cleanupFailures = new List<Exception>();

        try
        {
            rowDb = rowScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var txManager = rowScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();

            txScope = await txManager.BeginSpatialTransactionAsync(orchard.Id);
            Assert.That(txScope.IsAcquired, Is.True, "Simulated Row writer must acquire spatial protocol lock.");

            // Capture writer SPID directly from rowDb active transaction connection
            var rowConn = rowDb.Database.GetDbConnection();
            if (rowConn.State != ConnectionState.Open)
            {
                await rowConn.OpenAsync();
            }

            await using (var spidCmd = rowConn.CreateCommand())
            {
                spidCmd.Transaction = rowDb.Database.CurrentTransaction?.GetDbTransaction();
                spidCmd.CommandText = "SELECT @@SPID;";
                var writerSpidObj = await spidCmd.ExecuteScalarAsync();
                var writerSpid = Convert.ToInt32(writerSpidObj, CultureInfo.InvariantCulture);

                // Create and persist a planting row at longitude 105.735 inside the current zone (105.71..105.74)
                var rowLine = new LineString([new Coordinate(105.735, 10.02), new Coordinate(105.735, 10.03)]) { SRID = 4326 };
                var plantingRowLegacyCode = "ROW-MUTUAL-EXCLUSION";
                var plantingRow = PlantingRow.Create(zoneId, "Hàng Cam 01", rowLine);
                rowDb.PlantingRows.Add(plantingRow);
                rowDb.Entry(plantingRow).SetLegacyCatalogCode("RowCode", plantingRowLegacyCode);
                await rowDb.SaveChangesAsync();

                // Dispatch PUT against the spatial endpoint while the Row writer is actively holding the lock in SQL Server
                putTask = contentionClient.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}", updateRequest, contenderCts.Token);

                // Await contender to reach BeginSpatialTransactionAsync and capture contender SPID (finite deadline 2000ms)
                var spidTimeoutTask = Task.Delay(2000);
                var spidWait = await Task.WhenAny(contenderSpidTcs.Task, putTask, spidTimeoutTask);
                if (spidWait == putTask)
                {
                    var earlyResponse = await putTask;
                    var earlyBody = await earlyResponse.Content.ReadAsStringAsync();
                    Assert.Fail($"PUT request completed prematurely (Status: {earlyResponse.StatusCode}) before contender SPID was captured. Body: {earlyBody}");
                }

                if (spidWait == spidTimeoutTask)
                {
                    Assert.Fail("Timed out after 2000ms waiting for contender SPID to be captured.");
                }

                var contenderSpid = await contenderSpidTcs.Task;

                // Monitor DMV contention via dedicated monitor DbContext
                monitorDb = monitorScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var monitorConn = monitorDb.Database.GetDbConnection();
                if (monitorConn.State != ConnectionState.Open)
                {
                    await monitorConn.OpenAsync();
                }

                var contentionObserved = false;
                using var pollCts = new CancellationTokenSource(2500);

                await using var dmvCmd = monitorConn.CreateCommand();
                dmvCmd.CommandText = @"
                    SELECT
                        w.session_id AS ContenderSessionId,
                        w.wait_type,
                        w.wait_duration_ms,
                        tl_waiter.resource_type,
                        tl_waiter.request_mode,
                        tl_waiter.request_status,
                        tl_waiter.resource_description
                    FROM sys.dm_os_waiting_tasks w
                    JOIN sys.dm_tran_locks tl_waiter
                        ON w.resource_address = tl_waiter.lock_owner_address
                    JOIN sys.dm_tran_locks tl_holder
                        ON tl_waiter.resource_type = tl_holder.resource_type
                       AND tl_waiter.resource_database_id = tl_holder.resource_database_id
                       AND tl_waiter.resource_description = tl_holder.resource_description
                    WHERE w.session_id = @contenderSpid
                      AND w.blocking_session_id = @writerSpid
                      AND tl_waiter.request_session_id = @contenderSpid
                      AND tl_holder.request_session_id = @writerSpid
                      AND tl_holder.request_status IN ('GRANT', 'GRANTED')
                      AND tl_holder.request_mode = 'X'
                      AND tl_waiter.request_status = 'WAIT'
                      AND tl_waiter.request_mode = 'X'
                      AND tl_waiter.resource_type = 'APPLICATION'
                      AND tl_waiter.resource_database_id = DB_ID()
                      AND (tl_holder.resource_description LIKE '%:Orchard[_]Spatial[_]' + LEFT(@orchardHex, 16) + ':%'
                           OR tl_holder.resource_description LIKE '%:[[]Orchard[_]Spatial[_]' + LEFT(@orchardHex, 16) + ']:%');";

                var contenderSpidParam = dmvCmd.CreateParameter();
                contenderSpidParam.ParameterName = "@contenderSpid";
                contenderSpidParam.Value = contenderSpid;
                dmvCmd.Parameters.Add(contenderSpidParam);

                var writerSpidParam = dmvCmd.CreateParameter();
                writerSpidParam.ParameterName = "@writerSpid";
                writerSpidParam.Value = writerSpid;
                dmvCmd.Parameters.Add(writerSpidParam);

                var orchardHexParam = dmvCmd.CreateParameter();
                orchardHexParam.ParameterName = "@orchardHex";
                orchardHexParam.Value = orchard.Id.ToString("N");
                dmvCmd.Parameters.Add(orchardHexParam);

                while (!pollCts.Token.IsCancellationRequested)
                {
                    if (putTask.IsCompleted)
                    {
                        var earlyResponse = await putTask;
                        var earlyBody = await earlyResponse.Content.ReadAsStringAsync();
                        Assert.Fail($"Contender HTTP request completed prematurely (Status: {earlyResponse.StatusCode}) before DMV contention was observed. Body: {earlyBody}");
                    }

                    try
                    {
                        await using var reader = await dmvCmd.ExecuteReaderAsync(pollCts.Token);
                        if (await reader.ReadAsync(pollCts.Token))
                        {
                            contentionObserved = true;
                            break;
                        }
                    }
                    catch (Microsoft.Data.SqlClient.SqlException sqlEx) when (sqlEx.Number == 297)
                    {
                        throw new InvalidOperationException("SQL Server Error 297: Missing VIEW SERVER PERFORMANCE STATE permission to query sys.dm_os_waiting_tasks and sys.dm_tran_locks.", sqlEx);
                    }
                    catch (OperationCanceledException) when (pollCts.IsCancellationRequested)
                    {
                        break;
                    }

                    try
                    {
                        await Task.Delay(30, pollCts.Token);
                    }
                    catch (OperationCanceledException) when (pollCts.IsCancellationRequested)
                    {
                        break;
                    }
                }

                var diagnosticSummary = "[DiagnosticSnapshot: Skipped/NotRun]";
                if (!contentionObserved)
                {
                    long contenderLockEnteringTimestamp = 0;
                    var hasValidTimestamp = lockEnteringTimestampTcs.Task.IsCompletedSuccessfully &&
                        (contenderLockEnteringTimestamp = await lockEnteringTimestampTcs.Task) > 0;

                    if (!hasValidTimestamp)
                    {
                        diagnosticSummary = "[DiagnosticSnapshot: BypassedDueToMissingOrInvalidTimestamp]";
                    }
                    else
                    {
                        var elapsedMs = Stopwatch.GetElapsedTime(contenderLockEnteringTimestamp).TotalMilliseconds;
                        var remainingBudgetMs = 4000.0 - elapsedMs;

                        if (remainingBudgetMs < 500.0)
                        {
                            diagnosticSummary = $"[DiagnosticSnapshot: BypassedDueToLowRemainingBudget (Elapsed={elapsedMs:F0}ms, Remaining={remainingBudgetMs:F0}ms < 500ms)]";
                        }
                        else
                        {
                            var diagnosticBudgetMs = (int)Math.Min(remainingBudgetMs, 1000.0);
                            using var diagCts = CancellationTokenSource.CreateLinkedTokenSource(contenderCts.Token);
                            diagCts.CancelAfter(diagnosticBudgetMs);

                            var waitingTasks = new List<string>();
                            var tranLocks = new List<string>();

                            DbCommand? diagCmd = null;
                            try
                            {
                                diagCmd = monitorConn.CreateCommand();
                                diagCmd.CommandText = @"
                                    SELECT session_id, wait_type, wait_duration_ms, blocking_session_id, resource_address
                                    FROM sys.dm_os_waiting_tasks
                                    WHERE session_id IN (@contenderSpid, @writerSpid);

                                    SELECT request_session_id, resource_type, request_mode, request_status, resource_description, lock_owner_address
                                    FROM sys.dm_tran_locks
                                    WHERE request_session_id IN (@contenderSpid, @writerSpid)
                                      AND resource_database_id = DB_ID()
                                      AND resource_type = 'APPLICATION';";

                                var diagContenderParam = diagCmd.CreateParameter();
                                diagContenderParam.ParameterName = "@contenderSpid";
                                diagContenderParam.Value = contenderSpid;
                                diagCmd.Parameters.Add(diagContenderParam);

                                var diagWriterParam = diagCmd.CreateParameter();
                                diagWriterParam.ParameterName = "@writerSpid";
                                diagWriterParam.Value = writerSpid;
                                diagCmd.Parameters.Add(diagWriterParam);

                                try
                                {
                                    await using var reader = await diagCmd.ExecuteReaderAsync(CommandBehavior.Default, diagCts.Token);

                                    while (await reader.ReadAsync(diagCts.Token))
                                    {
                                        var sid = FormatDiagnosticValue(reader.GetValue(0));
                                        var waitType = FormatDiagnosticValue(reader.GetValue(1));
                                        var waitMs = FormatDiagnosticValue(reader.GetValue(2));
                                        var blockSid = FormatDiagnosticValue(reader.GetValue(3));
                                        var resAddr = FormatDiagnosticValue(reader.GetValue(4));
                                        waitingTasks.Add($"SPID={sid},WaitType={waitType},WaitMs={waitMs},BlockingSpid={blockSid},ResourceAddr={resAddr}");
                                    }

                                    if (await reader.NextResultAsync(diagCts.Token))
                                    {
                                        while (await reader.ReadAsync(diagCts.Token))
                                        {
                                            var reqSid = FormatDiagnosticValue(reader.GetValue(0));
                                            var resType = FormatDiagnosticValue(reader.GetValue(1));
                                            var reqMode = FormatDiagnosticValue(reader.GetValue(2));
                                            var reqStatus = FormatDiagnosticValue(reader.GetValue(3));
                                            var resDesc = FormatDiagnosticValue(reader.GetValue(4));
                                            var ownerAddr = FormatDiagnosticValue(reader.GetValue(5));
                                            tranLocks.Add($"SPID={reqSid},Type={resType},Mode={reqMode},Status={reqStatus},Resource={resDesc},OwnerAddr={ownerAddr}");
                                        }
                                    }

                                    var wtStr = waitingTasks.Count > 0 ? string.Join("; ", waitingTasks) : "None";
                                    var tlStr = tranLocks.Count > 0 ? string.Join("; ", tranLocks) : "None";
                                    var diagElapsedMs = Stopwatch.GetElapsedTime(contenderLockEnteringTimestamp).TotalMilliseconds - elapsedMs;
                                    diagnosticSummary = $"[DiagnosticSnapshot: BudgetAllocated={diagnosticBudgetMs}ms, Elapsed={diagElapsedMs:F0}ms, WaitingTasks: [{wtStr}], TranLocks: [{tlStr}]]";
                                }
                                catch (Exception diagReaderEx)
                                {
                                    try
                                    {
                                        diagCmd.Cancel();
                                    }
                                    catch
                                    {
                                        // Ignore cancellation failures to preserve diagnostic error reporting
                                    }

                                    diagnosticSummary = $"[DiagnosticSnapshot: Error={diagReaderEx.GetType().Name}]";
                                }
                            }
                            catch (Exception diagSetupEx)
                            {
                                diagnosticSummary = $"[DiagnosticSnapshot: SetupError={diagSetupEx.GetType().Name}]";
                            }
                            finally
                            {
                                if (diagCmd != null)
                                {
                                    try
                                    {
                                        await diagCmd.DisposeAsync();
                                    }
                                    catch
                                    {
                                        // Best-effort disposal to avoid masking original assertion
                                    }
                                }
                            }
                        }
                    }
                }

                Assert.That(contentionObserved, Is.True, $"Contention was not observed in SQL Server DMVs within the 2500ms observation budget while Row writer held exclusive lock. {diagnosticSummary}");

                // Verify contender has NOT finished acquiring the lock and HTTP request has not completed while Row writer holds exclusive lock.
                Assert.Multiple(() =>
                {
                    Assert.That(lockAcquired.Task.IsCompleted, Is.False, "Contender must not acquire spatial lock while Row writer holds exclusive lock.");
                    Assert.That(putTask.IsCompleted, Is.False, "PUT request must remain pending and not complete while Row writer holds exclusive lock.");
                });
            }

            // Commit the row transaction and release the spatial lock, unblocking the waiting PUT request in SQL Server
            await txScope.CommitAsync();

            // Await with finite timeout (10s) that the contender finishes acquiring the lock and/or completes the HTTP request
            var acquireTimeout = Task.Delay(TimeSpan.FromSeconds(10));
            var acquireWait = await Task.WhenAny(lockAcquired.Task, putTask, acquireTimeout);
            Assert.That(acquireWait, Is.Not.EqualTo(acquireTimeout), "Contender timed out waiting to acquire spatial lock after Row writer commit.");

            Assert.That(lockAcquired.Task.IsCompleted, Is.True, "Contender must complete spatial lock acquisition after Row writer commits.");
            Assert.That(await lockAcquired.Task, Is.True, "SpatialTransactionScope must have IsAcquired == true.");

            // Await with finite timeout (10s) that the contender completes HTTP request and response is available
            var responseTimeout = Task.Delay(TimeSpan.FromSeconds(10));
            var responseWait = await Task.WhenAny(putTask, responseTimeout);
            Assert.That(responseWait, Is.Not.EqualTo(responseTimeout), "Contender timed out waiting for HTTP response after acquiring spatial lock.");

            var putResponse = await putTask;

            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var finalZone = await verifyDb.Zones.AsNoTracking().FirstAsync(z => z.Id == zoneId);
#if NAME_KEY_DROP
            var rowPersisted = await verifyDb.PlantingRows.AsNoTracking().AnyAsync(r => r.ZoneId == zoneId && r.RowName == "Hàng Cam 01");
#else
            var rowPersisted = await verifyDb.PlantingRows.AsNoTracking().AnyAsync(r => r.ZoneId == zoneId && EF.Property<string>(r, "RowCode") == "ROW-MUTUAL-EXCLUSION");
#endif
            var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Update");

            // Assert
            Assert.Multiple(() =>
            {
                Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), "Zone shrink must be rejected because concurrent row writer committed a row outside proposed polygon.");
                Assert.That(finalZone.ZonePolygon.EnvelopeInternal.MaxX, Is.EqualTo(105.74), "Zone polygon must remain intact at original boundary.");
                Assert.That(rowPersisted, Is.True, "Row committed by concurrent writer must exist in DB.");
                Assert.That(audit, Is.Null, "Rejected zone update must not write ChangeHistory audit.");
            });
        }
        catch (Exception ex)
        {
            originalException = ex;
        }
        finally
        {
            // Bước 1 — Phát tín hiệu hủy Contender Client Request
            if (putTask != null && !putTask.IsCompleted)
            {
                try
                {
                    await contenderCts.CancelAsync();
                }
                catch (Exception ex)
                {
                    cleanupFailures.Add(new InvalidOperationException(FormatSafeException("ContenderClientCancel", ex), ex));
                }
            }

            // Bước 2 — Giải phóng Writer để Unblock Server (Bắt buộc dùng CancellationToken.None)
            if (txScope != null)
            {
                try
                {
                    await txScope.RollbackAsync(CancellationToken.None);
                    await txScope.DisposeAsync();
                }
                catch (Exception ex)
                {
                    _fixtureTainted = true;
                    _fixtureTaintedReason = FormatSafeException("WriterScopeRollbackOrDispose", ex);
                    cleanupFailures.Add(new InvalidOperationException(_fixtureTaintedReason, ex));
                }
            }

            if (rowDb != null)
            {
                try
                {
                    await rowDb.DisposeAsync();
                }
                catch (Exception ex)
                {
                    _fixtureTainted = true;
                    _fixtureTaintedReason = FormatSafeException("WriterRowDbDispose", ex);
                    cleanupFailures.Add(new InvalidOperationException(_fixtureTaintedReason, ex));
                }
            }

            // Bước 3 — Quan sát Hoàn tất Vòng đời Máy chủ trong Hạn An toàn 5000ms & Đánh giá Terminal Safety
            if (putTask != null)
            {
                var serverTerminalSignal = Task.WhenAny(
                    contenderScopeDisposedTcs.Task,
                    contenderBeginFailedTcs.Task,
                    contenderScopeDisposeFailedTcs.Task);

                var combinedWaitTask = Task.WhenAll(putTask, serverTerminalSignal);
                var timeoutTask = Task.Delay(5000);
                var completedWaitTask = await Task.WhenAny(combinedWaitTask, timeoutTask);

                if (serverTerminalSignal.IsCompleted)
                {
                    if (contenderBeginFailedTcs.Task.IsFaulted)
                    {
                        var beginEx = contenderBeginFailedTcs.Task.Exception?.InnerException;
                        _fixtureTainted = true;
                        _fixtureTaintedReason = FormatSafeException("ContenderBeginSpatialTransaction", beginEx);
                        cleanupFailures.Add(new InvalidOperationException(_fixtureTaintedReason, beginEx));
                    }
                    else if (contenderScopeDisposeFailedTcs.Task.IsFaulted)
                    {
                        var disposeEx = contenderScopeDisposeFailedTcs.Task.Exception?.InnerException;
                        _fixtureTainted = true;
                        _fixtureTaintedReason = FormatSafeException("ContenderScopeDispose", disposeEx);
                        cleanupFailures.Add(new InvalidOperationException(_fixtureTaintedReason, disposeEx));
                    }
                    else if (contenderScopeDisposedTcs.Task.IsCompletedSuccessfully)
                    {
                        var isCleanDisposal = await contenderScopeDisposedTcs.Task;
                        if (!isCleanDisposal)
                        {
                            _fixtureTainted = true;
                            _fixtureTaintedReason = "ContenderScopeDisposedReportedFalse";
                            cleanupFailures.Add(new InvalidOperationException(_fixtureTaintedReason));
                        }
                    }
                }
                else
                {
                    _fixtureTainted = true;
                    _fixtureTaintedReason = "ContenderServerPipelineTimeout5000ms";
                    cleanupFailures.Add(new TimeoutException(_fixtureTaintedReason));
                }

                if (putTask.IsCompleted)
                {
                    if (putTask.IsFaulted)
                    {
                        var clientEx = putTask.Exception?.InnerException;
                        if (clientEx is not OperationCanceledException)
                        {
                            cleanupFailures.Add(new InvalidOperationException(FormatSafeException("ContenderClientRequest", clientEx), clientEx));
                        }
                    }
                }
                else
                {
                    _fixtureTainted = true;
                    _fixtureTaintedReason = "ContenderClientRequestTimeout5000ms";
                    cleanupFailures.Add(new TimeoutException(_fixtureTaintedReason));
                }
            }

            // Bước 4 — Dọn dẹp Monitor DbContext (LUÔN CHẠY dù Bước 2 hay Bước 3 Gặp Lỗi)
            if (monitorDb != null)
            {
                try
                {
                    await monitorDb.DisposeAsync();
                }
                catch (Exception ex)
                {
                    _fixtureTainted = true;
                    _fixtureTaintedReason = FormatSafeException("MonitorDbDispose", ex);
                    cleanupFailures.Add(new InvalidOperationException(_fixtureTaintedReason, ex));
                }
            }

            try
            {
                monitorScope.Dispose();
            }
            catch (Exception ex)
            {
                cleanupFailures.Add(new InvalidOperationException(FormatSafeException("MonitorScopeDispose", ex), ex));
            }

            try
            {
                rowScope.Dispose();
            }
            catch (Exception ex)
            {
                cleanupFailures.Add(new InvalidOperationException(FormatSafeException("RowScopeDispose", ex), ex));
            }
        }

        // Bước 5 — Xử lý Báo cáo Lỗi Cleanup và Ngoại lệ Gốc (Không Nuốt Lỗi, Báo Cáo Trung Thực)
        if (originalException != null)
        {
            if (cleanupFailures.Count > 0)
            {
                var safeFailureSummary = string.Join("; ", cleanupFailures.Select(e => FormatSafeException(e.GetType().Name, e.InnerException ?? e)));
                try
                {
                    originalException.Data["CleanupFailures"] = safeFailureSummary;
                    await TestContext.Out.WriteLineAsync($"[TestCleanupFailures] {safeFailureSummary}");
                }
                catch
                {
                    // Best-effort to avoid masking originalException
                }
            }

            ExceptionDispatchInfo.Capture(originalException).Throw();
        }

        if (cleanupFailures.Count > 0)
        {
            var safeFailureSummary = string.Join("; ", cleanupFailures.Select(e => FormatSafeException(e.GetType().Name, e.InnerException ?? e)));
            throw new AggregateException($"Test logic succeeded but resource cleanup failed or database state is tainted: {safeFailureSummary}", cleanupFailures);
        }
    }

    [Test]
    public async Task SpatialCommand_WhenLockAcquisitionTimesOut_Returns409ConflictWithoutExecutingHandler()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var boundaryGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var boundaryDto = await boundaryGet.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

        // Hold the exclusive spatial transaction lock on orchard.Id from an external scope
        using var holdingScope = _factory.Services.CreateScope();
        var txManager = holdingScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();
        await using var heldLock = await txManager.BeginSpatialTransactionAsync(orchard.Id);
        Assert.That(heldLock.IsAcquired, Is.True, "External holding scope must acquire exclusive spatial lock.");

        // Act - Send spatial command (POST /api/orchards/{orchardId}/boundary) while lock is held.
        // SpatialTransactionManager executes sp_getapplock with @LockTimeout = 5000ms.
        // Upon timeout, sp_getapplock returns -1 (isAcquired: false), and SpatialTransactionBehaviour
        // intercepts it before calling next(), returning 409 ConcurrencyConflict without executing the handler.
        var configureRequest = new ConfigureBoundaryRequest(
            CreateGeoJsonPolygon(105.71, 10.01, 105.76, 10.06),
            boundaryDto!.RowVersion);

        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", configureRequest);

        // Release the held lock so verify queries can run cleanly
        await heldLock.CommitAsync();

        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalOrchard = await verifyDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchard.Id);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchard.Id).ToListAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), "Lock timeout/negative acquisition must return 409 Conflict.");
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(finalOrchard.RowVersion, Is.EqualTo(Convert.FromBase64String(boundaryDto.RowVersion)), "Handler must not execute; RowVersion must remain unchanged.");
            Assert.That(audits, Is.Empty, "Handler must not execute; no audit records must be written.");
        });
    }

    [Test]
    public async Task SpatialCommand_WhenTransactionFailsOrCancelled_RollsBackAllMutationsAndReleasesLock()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        // 1. Test rollback on handler business failure (pre-mutation domain validation):
        // Send a CreateZone request with coordinates outside the orchard boundary (108.0, 15.0).
        // Handler returns Result.Failure(ZoneErrors.NotWithinOrchardBoundary), triggering scope.RollbackAsync() in behaviour.
        var invalidCreateRequest = new CreateZoneRequest(
            "Khu Ngoài Biên Thất Bại",
            CreateGeoJsonPolygon(108.01, 15.01, 108.04, 15.04));

        var failureResponse = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", invalidCreateRequest);
        var failureProblem = await failureResponse.Content.ReadFromJsonAsync<JsonDocument>();

        using (var verifyScope1 = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
            var zoneExists = await verifyDb.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && z.ZoneName == invalidCreateRequest.ZoneName);
            var auditExists = await verifyDb.ChangeHistories.AnyAsync(h => h.EntityType == nameof(Zone) && h.ChangedBy == ownerId);
#else
            var zoneExists = await verifyDb.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && EF.Property<string>(z, "ZoneCode") == "ZN-FAIL-ROLLBACK");
            var auditExists = await verifyDb.ChangeHistories.AnyAsync(h => h.EntityType == "Zone" && h.NewValues != null && h.NewValues.Contains("ZN-FAIL-ROLLBACK"));
#endif
            var txManager = verifyScope1.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();

            // Verify advisory lock was released immediately after behaviour rolled back on failure
            await using var lockProbeScope = await txManager.BeginSpatialTransactionAsync(orchard.Id);

            Assert.Multiple(() =>
            {
                Assert.That(failureResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(failureProblem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary.Code));
                Assert.That(zoneExists, Is.False, "Handler failure rolled back by SpatialTransactionBehaviour must not persist zone.");
                Assert.That(auditExists, Is.False, "Handler failure rolled back by SpatialTransactionBehaviour must not persist audit.");
                Assert.That(lockProbeScope.IsAcquired, Is.True, "Advisory application lock must be cleanly released after failure rollback.");
            });
        }

        // 2. Test rollback after active mutations have been flushed into the active SQL transaction (post-mutation failure):
        // In standard CQRS execution, the handler adds Zone and ChangeHistory entities to DbContext (EntityState.Added)
        // and returns Result.Success. UnitOfWorkBehaviour then calls IUnitOfWork.SaveChangesAsync.
        // We use a derived test host with FaultInjectingUnitOfWork to verify that mutations are flushed to SQL Server
        // before injecting a ConcurrencyConflict failure, proving that SpatialTransactionBehaviour rolls back flushed mutations.
        var mutationFlushed = false;
        using var faultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IUnitOfWork>();
                services.AddScoped<IUnitOfWork>(sp =>
                {
                    var context = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new UnitOfWork(context);
                    return new FaultInjectingUnitOfWork(inner, context, db =>
                    {
                        var flushedZones = db.ChangeTracker.Entries<Zone>().Where(e => e.State == EntityState.Unchanged).ToList();
                        var flushedAudits = db.ChangeTracker.Entries<ChangeHistory>().Where(e => e.State == EntityState.Unchanged).ToList();
                        if (flushedZones.Count == 1 && flushedAudits.Count == 1)
                        {
                            mutationFlushed = true;
                        }

                        return Task.FromResult<Result?>(Result.Failure(CommonErrors.ConcurrencyConflict));
                    });
                });
            });
        });

        using var faultClient = faultFactory.CreateClient();
        faultClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        var validCreateRequest = new CreateZoneRequest(
            "Khu Hợp Lệ Bị Lỗi UoW",
            CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04));

        var uowFailResponse = await faultClient.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", validCreateRequest);
        var uowProblem = await uowFailResponse.Content.ReadFromJsonAsync<JsonDocument>();

        using (var verifyScope2 = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
            var postMutationZoneExists = await verifyDb.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && z.ZoneName == validCreateRequest.ZoneName);
            var postMutationAuditExists = await verifyDb.ChangeHistories.AnyAsync(h => h.EntityType == nameof(Zone) && h.ChangedBy == ownerId);
#else
            var postMutationZoneExists = await verifyDb.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && EF.Property<string>(z, "ZoneCode") == "ZN-MUTATION-ROLLBACK");
            var postMutationAuditExists = await verifyDb.ChangeHistories.AnyAsync(h => h.EntityType == "Zone" && h.NewValues != null && h.NewValues.Contains("ZN-MUTATION-ROLLBACK"));
#endif
            var txManager = verifyScope2.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();

            await using var lockProbeScope = await txManager.BeginSpatialTransactionAsync(orchard.Id);

            Assert.Multiple(() =>
            {
                Assert.That(mutationFlushed, Is.True, "Zone and audit mutations must be flushed to the database transaction before UnitOfWork failure.");
                Assert.That(uowFailResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(uowProblem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
                Assert.That(postMutationZoneExists, Is.False, "Flushed mutations in database transaction must be completely rolled back when UnitOfWork fails.");
                Assert.That(postMutationAuditExists, Is.False, "Flushed audit in database transaction must be completely rolled back when UnitOfWork fails.");
                Assert.That(lockProbeScope.IsAcquired, Is.True, "Advisory application lock must be cleanly released after post-mutation rollback.");
            });
        }

        // 3. Test rollback on cancellation occurring after mutations have been flushed in the active SQL transaction:
        // In this scenario, we pass a real CancellationToken linked to a CancellationTokenSource.
        // After inner.SaveChangesAsync has flushed mutations to the active SQL Server transaction,
        // the CancellationTokenSource is cancelled and ThrowIfCancellationRequested() is called.
        // We verify that:
        //  a) The HTTP client observes OperationCanceledException and request token is cancelled.
        //  b) SpatialTransactionBehaviour catches OperationCanceledException and invokes RollbackAsync(CancellationToken.None),
        //     ensuring cleanup succeeds even though the request token was cancelled.
        //  c) Flushed mutations in SQL Server are completely rolled back and the spatial lock is cleanly released.
        CancellationToken? rollbackTokenObserved = null;
        var cancelMutationFlushed = false;
        using var requestCts = new CancellationTokenSource();

        using var cancelFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpatialTransactionManager>();
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    return new RollbackTrackingSpatialTransactionManager(
                        new SpatialTransactionManager(db),
                        ct => rollbackTokenObserved = ct);
                });

                services.RemoveAll<IUnitOfWork>();
                services.AddScoped<IUnitOfWork>(sp =>
                {
                    var context = sp.GetRequiredService<ApplicationDbContext>();
                    var inner = new UnitOfWork(context);
                    return new FaultInjectingUnitOfWork(inner, context, async db =>
                    {
                        var flushedZones = db.ChangeTracker.Entries<Zone>().Where(e => e.State == EntityState.Unchanged).ToList();
                        var flushedAudits = db.ChangeTracker.Entries<ChangeHistory>().Where(e => e.State == EntityState.Unchanged).ToList();
                        if (flushedZones.Count == 1 && flushedAudits.Count == 1)
                        {
                            cancelMutationFlushed = true;
                        }

                        // Truly cancel the request token
                        await requestCts.CancelAsync();

                        // Throw OperationCanceledException associated with the cancelled token
                        requestCts.Token.ThrowIfCancellationRequested();

                        return null;
                    });
                });
            });
        });

        using var cancelClient = cancelFactory.CreateClient();
        cancelClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        var cancelRequest = new CreateZoneRequest(
            "Khu Huỷ Bỏ Token Sau Mutation",
            CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04));

        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, $"/api/orchards/{orchard.Id}/zones")
        {
            Content = JsonContent.Create(cancelRequest)
        };

        OperationCanceledException? caughtCancellation = null;
        try
        {
            await cancelClient.SendAsync(requestMessage, requestCts.Token);
        }
        catch (OperationCanceledException ex)
        {
            caughtCancellation = ex;
        }

        using var verifyScope3 = _factory.Services.CreateScope();
        var verifyDb3 = verifyScope3.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var cancelZoneExists = await verifyDb3.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && z.ZoneName == cancelRequest.ZoneName);
        var cancelAuditExists = await verifyDb3.ChangeHistories.AnyAsync(h => h.EntityType == nameof(Zone) && h.ChangedBy == ownerId);
#else
        var cancelZoneExists = await verifyDb3.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && EF.Property<string>(z, "ZoneCode") == "ZN-CANCEL-ROLLBACK");
        var cancelAuditExists = await verifyDb3.ChangeHistories.AnyAsync(h => h.EntityType == "Zone" && h.NewValues != null && h.NewValues.Contains("ZN-CANCEL-ROLLBACK"));
#endif
        var verifyTxManager3 = verifyScope3.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();

        await using var nextScope = await verifyTxManager3.BeginSpatialTransactionAsync(orchard.Id);

        Assert.Multiple(() =>
        {
            Assert.That(caughtCancellation, Is.Not.Null, "HTTP request must observe and surface OperationCanceledException when request token is cancelled.");
            Assert.That(requestCts.IsCancellationRequested, Is.True, "Request CancellationTokenSource must be truly cancelled.");
            Assert.That(cancelMutationFlushed, Is.True, "Mutations must be flushed to the database transaction before cancellation is triggered.");
            Assert.That(rollbackTokenObserved.HasValue, Is.True, "SpatialTransactionScope.RollbackAsync must be invoked during cancellation cleanup.");
            Assert.That(rollbackTokenObserved!.Value.IsCancellationRequested, Is.False, "RollbackAsync must be invoked with CancellationToken.None, not the cancelled request token.");
            Assert.That(cancelZoneExists, Is.False, "Cancelled transaction must roll back flushed zone mutations in database.");
            Assert.That(cancelAuditExists, Is.False, "Cancelled transaction must roll back flushed audit records in database.");
            Assert.That(nextScope.IsAcquired, Is.True, "Advisory application lock must be cleanly released after cancellation rollback.");
        });
    }

    [Test]
    public async Task SpatialCommand_WhenCommitFails_RollsBackAllMutationsAndReleasesLock()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        // Use derived test host with CommitFaultInjectingSpatialTransactionManager to simulate an unhandled
        // database transaction commit failure occurring in SpatialTransactionBehaviour.CommitAsync
        // (AFTER next() and UnitOfWork have flushed mutations to the active SQL transaction, but BEFORE transaction commit).
        using var commitFaultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpatialTransactionManager>();
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var db = sp.GetRequiredService<ApplicationDbContext>();
                    return new CommitFaultInjectingSpatialTransactionManager(new SpatialTransactionManager(db));
                });
            });
        });

        using var commitFaultClient = commitFaultFactory.CreateClient();
        commitFaultClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        var request = new CreateZoneRequest(
            "Khu Lỗi Commit Giao Dịch",
            CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04));

        // Act - Send spatial command
        var response = await commitFaultClient.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert - SpatialTransactionBehaviour catches commit exception, calls scope.RollbackAsync(CancellationToken.None),
        // rethrows to GlobalExceptionHandler which formats 500 ProblemDetails, and releases the advisory lock.
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var zoneExists = await verifyDb.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && z.ZoneName == request.ZoneName);
        var attemptedName = JsonSerializer.Serialize(request.ZoneName);
        var auditExists = await verifyDb.ChangeHistories.AnyAsync(h => h.EntityType == nameof(Zone) && h.NewValues != null && h.NewValues.Contains(attemptedName));
#else
        var zoneExists = await verifyDb.Zones.AnyAsync(z => z.MemberOrchardId == orchard.Id && EF.Property<string>(z, "ZoneCode") == "ZN-COMMIT-FAIL-ROLLBACK");
        var auditExists = await verifyDb.ChangeHistories.AnyAsync(h => h.EntityType == "Zone" && h.NewValues != null && h.NewValues.Contains("ZN-COMMIT-FAIL-ROLLBACK"));
#endif
        var txManager = verifyScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();

        await using var lockProbeScope = await txManager.BeginSpatialTransactionAsync(orchard.Id);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError), "Uncaught commit failure must return HTTP 500 ProblemDetails.");
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));
            Assert.That(zoneExists, Is.False, "Commit failure rolled back by SpatialTransactionBehaviour must not persist zone.");
            Assert.That(auditExists, Is.False, "Commit failure rolled back by SpatialTransactionBehaviour must not persist audit.");
            Assert.That(lockProbeScope.IsAcquired, Is.True, "Advisory application lock must be cleanly released after commit failure rollback.");
        });
    }

    private sealed class ContentionObservingSpatialTransactionManager(
        ISpatialTransactionManager inner,
        ApplicationDbContext dbContext,
        TaskCompletionSource<int> contenderSpidTcs,
        TaskCompletionSource<bool> lockEntering,
        TaskCompletionSource<long> lockEnteringTimestampTcs,
        TaskCompletionSource<bool> lockAcquired,
        TaskCompletionSource<bool> contenderScopeDisposedTcs,
        TaskCompletionSource<Exception> contenderBeginFailedTcs,
        TaskCompletionSource<Exception> contenderScopeDisposeFailedTcs) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            try
            {
                var conn = dbContext.Database.GetDbConnection();
                if (conn.State != ConnectionState.Open)
                {
                    await conn.OpenAsync(ct);
                }

                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT @@SPID;";
                var spidObj = await cmd.ExecuteScalarAsync(ct);
                var spid = Convert.ToInt32(spidObj, CultureInfo.InvariantCulture);
                contenderSpidTcs.TrySetResult(spid);
            }
            catch (Exception ex)
            {
                contenderSpidTcs.TrySetException(ex);
            }

            var enteringTimestamp = Stopwatch.GetTimestamp();
            lockEnteringTimestampTcs.TrySetResult(enteringTimestamp);
            lockEntering.TrySetResult(true);

            ISpatialTransactionScope scope;
            try
            {
                scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            }
            catch (Exception ex)
            {
                contenderBeginFailedTcs.TrySetException(ex);
                throw;
            }

            lockAcquired.TrySetResult(scope.IsAcquired);

            return new ContentionObservingSpatialTransactionScope(
                scope,
                contenderScopeDisposedTcs,
                contenderScopeDisposeFailedTcs);
        }
    }

    private static string FormatDiagnosticValue(object? val) =>
        val switch
        {
            null or DBNull => "null",
            byte[] b => "0x" + Convert.ToHexString(b),
            _ => val.ToString() ?? "null"
        };

    private static string FormatSafeException(string stage, Exception? ex)
    {
        if (ex == null)
        {
            return $"{stage}:Unknown";
        }

        var typeName = ex.GetType().Name;
        if (ex is Microsoft.Data.SqlClient.SqlException sqlEx)
        {
            return $"{stage}:SqlException(Number={sqlEx.Number})";
        }

        return $"{stage}:{typeName}";
    }

    private sealed class ContentionObservingSpatialTransactionScope(
        ISpatialTransactionScope inner,
        TaskCompletionSource<bool> contenderScopeDisposedTcs,
        TaskCompletionSource<Exception> contenderScopeDisposeFailedTcs) : ISpatialTransactionScope
    {
        public bool IsAcquired => inner.IsAcquired;

        public Task CommitAsync(CancellationToken ct = default) => inner.CommitAsync(ct);

        public Task RollbackAsync(CancellationToken ct = default) => inner.RollbackAsync(ct);

        public async ValueTask DisposeAsync()
        {
            try
            {
                await inner.DisposeAsync();
                contenderScopeDisposedTcs.TrySetResult(true);
            }
            catch (Exception ex)
            {
                contenderScopeDisposeFailedTcs.TrySetException(ex);
                throw;
            }
        }
    }

    private sealed class FaultInjectingUnitOfWork(
        IUnitOfWork inner,
        ApplicationDbContext dbContext,
        Func<ApplicationDbContext, Task<Result?>> faultStrategy) : IUnitOfWork
    {
        public async Task<Result> SaveChangesAsync(CancellationToken ct = default)
        {
            var saveResult = await inner.SaveChangesAsync(ct);
            if (saveResult.IsFailure)
            {
                return saveResult;
            }

            var fault = await faultStrategy(dbContext);
            if (fault != null)
            {
                return fault;
            }

            return saveResult;
        }
    }

    private sealed class RollbackTrackingSpatialTransactionManager(
        ISpatialTransactionManager inner,
        Action<CancellationToken> onRollback) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            return new TrackingScope(scope, onRollback);
        }

        private sealed class TrackingScope(
            ISpatialTransactionScope inner,
            Action<CancellationToken> onRollback) : ISpatialTransactionScope
        {
            public bool IsAcquired => inner.IsAcquired;

            public Task CommitAsync(CancellationToken ct = default) => inner.CommitAsync(ct);

            public Task RollbackAsync(CancellationToken ct = default)
            {
                onRollback(ct);
                return inner.RollbackAsync(ct);
            }

            public ValueTask DisposeAsync() => inner.DisposeAsync();
        }
    }

    private sealed class CommitFaultInjectingSpatialTransactionManager(
        ISpatialTransactionManager inner) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            return new CommitFaultInjectingScope(scope);
        }

        private sealed class CommitFaultInjectingScope(ISpatialTransactionScope inner) : ISpatialTransactionScope
        {
            public bool IsAcquired => inner.IsAcquired;

            public Task CommitAsync(CancellationToken ct = default)
            {
                // Fault commit occurs BEFORE real database commit: throw an unhandled database commit exception
                throw new InvalidOperationException("Simulated SQL Server commit failure prior to transaction commit.");
            }

            public Task RollbackAsync(CancellationToken ct = default) => inner.RollbackAsync(ct);

            public ValueTask DisposeAsync() => inner.DisposeAsync();
        }
    }
}
