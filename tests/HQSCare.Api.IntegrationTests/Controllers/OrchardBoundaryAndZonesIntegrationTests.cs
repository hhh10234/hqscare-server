using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
#if !NAME_KEY_DROP
using System.Text.RegularExpressions;
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
#if !NAME_KEY_DROP
using HQSCare.Application.Features.MemberOrchards;
#endif
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
#if NAME_KEY_DROP
using HQSCare.Domain.Repositories;
#endif
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OrchardBoundaryAndZonesIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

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
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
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

    private static LineString CreateNtsLineString(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private static GeoJsonPolygon CreateGeoJsonPolygon(double minX, double minY, double maxX, double maxY) =>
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

    private async Task<(HttpClient Client, MemberOrchard Orchard, Guid OwnerId)> SetupOwnerAndOrchardAsync(bool withBoundary = false, double longitudeOffset = 0)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchard = MemberOrchard.Create(
            $"Vườn {suffix}",
            "Bến Tre",
            approximateArea: 2000m,
            contactInformation: "0901234567",
            ownerId: ownerId);

        if (withBoundary)
        {
            orchard.UpdateBoundary(CreateNtsPolygon(105.70 + longitudeOffset, 10.00, 105.80 + longitudeOffset, 10.10));
        }

        db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_{suffix}");
#endif
        await db.SaveChangesAsync();

        return (client, orchard, ownerId);
    }

    [Test]
    public async Task GetBoundary_WhenBoundaryNotConfigured_Returns200WithNullBoundaryAndValidRowVersion()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var dto = await response.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(dto.Boundary, Is.Null);
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.DoesNotThrow(() => Convert.FromBase64String(dto.RowVersion));
        });
    }

    [Test]
    public async Task GetBoundary_WhenBoundaryConfigured_Returns200WithBoundaryDto()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var dto = await response.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(dto.Boundary, Is.Not.Null);
            Assert.That(dto.Boundary!.Type, Is.EqualTo("Polygon"));
            Assert.That(dto.Boundary.Coordinates, Is.Not.Empty);
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public async Task ConfigureBoundary_WhenFirstConfigurationOnActiveOrchard_Returns200AndPersistsBoundaryAndAudit()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: false);

        var initialGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);
        var initialToken = initialDto!.RowVersion;

        // This success case owns a separate area from the legacy shared boundary fixtures.
        var polygonDto = CreateGeoJsonPolygon(-50.00, 10.00, -49.90, 10.10);
        var request = new ConfigureBoundaryRequest(polygonDto, initialToken);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);
        var resultDto = await response.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedOrchard = await db.MemberOrchards.FirstOrDefaultAsync(o => o.Id == orchard.Id);
        var audit = await db.ChangeHistories.FirstOrDefaultAsync(h => h.EntityType == "MemberOrchard" && h.EntityId == orchard.Id);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(resultDto, Is.Not.Null);
            Assert.That(resultDto!.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(resultDto.Boundary, Is.Not.Null);
            Assert.That(resultDto.Boundary!.Type, Is.EqualTo("Polygon"));
            Assert.That(resultDto.RowVersion, Is.Not.Null.And.Not.EqualTo(initialToken));
            Assert.That(savedOrchard?.Boundary, Is.Not.Null);
            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.Action, Is.EqualTo("Update"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task ConfigureBoundary_WhenCorrectionCoversAllExistingZones_Returns200AndUpdatesBoundary()
    {
        // A separate region keeps this correction independent of other owners' seeded boundaries.
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true, longitudeOffset: -160);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchard.Id, "Correction zone", CreateNtsPolygon(-54.28, 10.02, -54.26, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
        }

        var initialGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        var largerPolygon = CreateGeoJsonPolygon(-54.31, 9.99, -54.19, 10.11);
        var request = new ConfigureBoundaryRequest(largerPolygon, initialDto!.RowVersion);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);
        var resultDto = await response.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(resultDto, Is.Not.Null);
            Assert.That(resultDto!.RowVersion, Is.Not.Null.And.Not.EqualTo(initialDto.RowVersion));
        });
    }

    [Test]
    public async Task ConfigureBoundary_WhenOrchardInactive_Returns409BoundaryRequiresActiveOrchard()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tracked = await db.MemberOrchards.FirstAsync(o => o.Id == orchard.Id);
            tracked.Deactivate("Bảo trì định kỳ");
            await db.SaveChangesAsync();
        }

        var initialGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        var request = new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.80, 10.10), initialDto!.RowVersion);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(MemberOrchardErrors.BoundaryRequiresActiveOrchard.Code));
        });
    }

    [Test]
    public async Task ConfigureBoundary_WhenCorrectionExcludesExistingZone_Returns400ZonesOutsideCorrectedBoundary()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-EAST";
            var zone = Zone.Create(orchard.Id, "Khu Phía Đông", CreateNtsPolygon(105.76, 10.06, 105.79, 10.09));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
        }

        var initialGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        var shrunkenPolygon = CreateGeoJsonPolygon(105.70, 10.00, 105.75, 10.05);
        var request = new ConfigureBoundaryRequest(shrunkenPolygon, initialDto!.RowVersion);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code));
        });
    }

    [Test]
    public async Task ConfigureBoundary_WhenSelfIntersectingPolygon_Returns400BadRequest()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);

        var initialGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryResponse>(JsonOptions);

        var selfIntersecting = new GeoJsonPolygon(
            "Polygon",
            [
                [
                    [0.0, 0.0],
                    [1.0, 1.0],
                    [0.0, 1.0],
                    [1.0, 0.0],
                    [0.0, 0.0]
                ]
            ]);
        var request = new ConfigureBoundaryRequest(selfIntersecting, initialDto!.RowVersion);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task ConfigureBoundary_WhenStaleRowVersion_Returns409ConcurrencyConflict()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);

        var staleToken = Convert.ToBase64String(new byte[8]);
        // Isolate the RowVersion assertion from overlaps created by other tests.
        var request = new ConfigureBoundaryRequest(CreateGeoJsonPolygon(-49.00, 10.00, -48.90, 10.10), staleToken);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
        });
    }

    [Test]
    public async Task CreateZone_WhenValidWithinBoundary_Returns201CreatedAndLocationAndAudit()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var zonePolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04);
        var request = new CreateZoneRequest("Khu Vực A", zonePolygon);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var zoneDto = await response.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var locationHeader = response.Headers.Location?.ToString();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedZone = zoneDto != null ? await db.Zones.FirstOrDefaultAsync(z => z.Id == zoneDto.Id) : null;
        var audit = zoneDto != null ? await db.ChangeHistories.FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneDto.Id) : null;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(zoneDto, Is.Not.Null);
            Assert.That(zoneDto!.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(zoneDto.ZoneName, Is.EqualTo("Khu Vực A"));
            Assert.That(zoneDto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(locationHeader, Is.EqualTo($"/api/orchards/{orchard.Id}/zones/{zoneDto.Id}"));
            Assert.That(savedZone, Is.Not.Null);
            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.Action, Is.EqualTo("Create"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task CreateZone_WhenOrchardHasNoBoundary_Returns409OrchardBoundaryRequired()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);

        var zonePolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04);
        var request = new CreateZoneRequest("Khu Vực B", zonePolygon);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.OrchardBoundaryRequired.Code));
        });
    }

    [Test]
    public async Task CreateZone_WhenOutsideBoundary_Returns400NotWithinOrchardBoundary()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var outsidePolygon = CreateGeoJsonPolygon(105.85, 10.01, 105.90, 10.04);
        var request = new CreateZoneRequest("Khu Ngoài Vườn", outsidePolygon);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary.Code));
        });
    }

    [Test]
    public async Task CreateZone_WhenObsoleteCodeMatchesExistingZone_AllocatesItsOwnCode()
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        const string existingCode = "ZN-01";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zone = Zone.Create(orchard.Id, "Existing zone", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03));
        db.Zones.Add(zone);
        db.Entry(zone).SetLegacyCatalogCode("ZoneCode", existingCode);
        await db.SaveChangesAsync();

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", new
        {
            ZoneCode = existingCode,
            ZoneName = "New zone",
            ZonePolygon = CreateGeoJsonPolygon(105.74, 10.01, 105.76, 10.03)
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = body.RootElement.GetProperty("id").GetGuid();
        var stored = await db.Zones.FindAsync(id);
        Assert.That(stored, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(id, Is.Not.EqualTo(zone.Id));
            Assert.That(body.RootElement.GetProperty("zoneName").GetString(), Is.EqualTo("New zone"));
            Assert.That(body.RootElement.TryGetProperty("zoneCode", out _), Is.False);
#if NAME_KEY_DROP
            db.Entry(stored!).AssertV1NameKey("New zone");
#else
            Assert.That(db.Entry(stored!).Property<string>("ZoneCode").CurrentValue, Does.Match("^ZN-[0-9A-F]{32}$"));
#endif
        });
    }

    [Test]
    public async Task CreateZone_WhenOverlapsExistingZone_Returns409OverlapsWithExistingZone()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchard.Id, "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
        }

        var overlappingPolygon = CreateGeoJsonPolygon(105.73, 10.02, 105.76, 10.05);
        var request = new CreateZoneRequest("Khu Đè Lấn", overlappingPolygon);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.OverlapsWithExistingZone.Code));
        });
    }

    [Test]
    public async Task CreateZone_WhenTouchingBoundaryOnly_Returns201Created()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchard.Id, "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
        }

        var touchingPolygon = CreateGeoJsonPolygon(105.74, 10.01, 105.77, 10.04);
        var request = new CreateZoneRequest("Khu Chạm Biên", touchingPolygon);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task GetZones_WhenZonesExist_Returns200WithPaginatedListOrderedByNameThenId()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone3LegacyCode = "ZN-01";
            var zone3 = Zone.Create(orchard.Id, "Khu 3", CreateNtsPolygon(105.71, 10.01, 105.72, 10.02));
            var zone1LegacyCode = "ZN-03";
            var zone1 = Zone.Create(orchard.Id, "Khu 1", CreateNtsPolygon(105.73, 10.01, 105.74, 10.02));
            var zone2LegacyCode = "ZN-02";
            var zone2 = Zone.Create(orchard.Id, "Khu 2", CreateNtsPolygon(105.75, 10.01, 105.76, 10.02));
            await db.Zones.AddRangeAsync(zone3, zone1, zone2);
            db.Entry(zone1).SetLegacyCatalogCode("ZoneCode", zone1LegacyCode);
            db.Entry(zone2).SetLegacyCatalogCode("ZoneCode", zone2LegacyCode);
            db.Entry(zone3).SetLegacyCatalogCode("ZoneCode", zone3LegacyCode);
            await db.SaveChangesAsync();
        }

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones?pageNumber=1&pageSize=10");
        var pagedResult = await response.Content.ReadFromJsonAsync<PaginatedList<ZoneResponse>>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(pagedResult, Is.Not.Null);
            Assert.That(pagedResult!.Items.Count, Is.EqualTo(3));
            Assert.That(pagedResult.Items[0].ZoneName, Is.EqualTo("Khu 1"));
            Assert.That(pagedResult.Items[1].ZoneName, Is.EqualTo("Khu 2"));
            Assert.That(pagedResult.Items[2].ZoneName, Is.EqualTo("Khu 3"));
        });
    }

    [Test]
    public async Task GetZoneById_WhenZoneExists_Returns200WithZoneDto()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-DETAIL";
            var zone = Zone.Create(orchard.Id, "Khu Chi Tiết", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await response.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(zoneDto, Is.Not.Null);
            Assert.That(zoneDto!.Id, Is.EqualTo(zoneId));
            Assert.That(zoneDto.ZoneName, Is.EqualTo("Khu Chi Tiết"));
        });
    }

    [Test]
    public async Task UpdateZone_WhenValid_Returns200AndUpdatesDetailsAndAudit()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchard.Id, "Khu Cũ", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var initialZoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        var updatedPolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.75, 10.05);
        var request = new UpdateZoneRequest("Khu Đã Sửa Tên", updatedPolygon, initialZoneDto!.RowVersion);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}", request);
        var updatedDto = await response.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await verifyDb.ChangeHistories.FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updatedDto, Is.Not.Null);
            Assert.That(updatedDto!.ZoneName, Is.EqualTo("Khu Đã Sửa Tên"));
            Assert.That(updatedDto.RowVersion, Is.Not.Null.And.Not.EqualTo(initialZoneDto.RowVersion));
            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.Action, Is.EqualTo("Update"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task UpdateZone_WhenOverlapsAnotherZone_Returns409OverlapsWithExistingZone()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zone1Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone1LegacyCode = "ZN-01";
            var zone1 = Zone.Create(orchard.Id, "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03));
            var zone2LegacyCode = "ZN-02";
            var zone2 = Zone.Create(orchard.Id, "Khu 2", CreateNtsPolygon(105.75, 10.01, 105.77, 10.03));
            await db.Zones.AddRangeAsync(zone1, zone2);
            db.Entry(zone1).SetLegacyCatalogCode("ZoneCode", zone1LegacyCode);
            db.Entry(zone2).SetLegacyCatalogCode("ZoneCode", zone2LegacyCode);
            await db.SaveChangesAsync();
            zone1Id = zone1.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone1Id}");
        var initialZone1Dto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        var overlappingWithZone2 = CreateGeoJsonPolygon(105.74, 10.01, 105.76, 10.03);
        var request = new UpdateZoneRequest("Khu 1 Mở Rộng", overlappingWithZone2, initialZone1Dto!.RowVersion);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone1Id}", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.OverlapsWithExistingZone.Code));
        });
    }

    [Test]
    public async Task UpdateZone_WhenSelfOverlap_Returns200OK()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-SELF";
            var zone = Zone.Create(orchard.Id, "Khu Tự Giao", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var initialDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        var slightlyShifted = CreateGeoJsonPolygon(105.72, 10.02, 105.75, 10.05);
        var request = new UpdateZoneRequest("Khu Đã Dịch Chuyển", slightlyShifted, initialDto!.RowVersion);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}", request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task UpdateZone_WhenUpdatedPolygonExcludesExistingPlantingRows_Returns400BadRequest()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-ROW-GUARD";
            var zone = Zone.Create(orchard.Id, "Khu Có Luống Cây", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            // Seed planting row inside eastern portion of the zone (105.73)
            var rowLegacyCode = "ROW-GUARD-01";
            var row = PlantingRow.Create(zoneId, "Hàng Cam 1", CreateNtsLineString(105.73, 10.02, 105.73, 10.03));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        // Updated polygon shrinks to western half: 105.71 to 105.72, excluding the planting row at 105.73
        var excludedPolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.72, 10.04);
        var request = new UpdateZoneRequest("Khu Thu Hẹp Bỏ Luống", excludedPolygon, zoneDto!.RowVersion);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zoneInDb = await verifyDb.Zones.AsNoTracking().FirstAsync(z => z.Id == zoneId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Update");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.DoesNotContainAllPlantingRows.Code));
            Assert.That(zoneInDb.ZoneName, Is.EqualTo("Khu Có Luống Cây"), "Rejected update must not mutate zone in DB.");
            Assert.That(audit, Is.Null, "Rejected update must not record ChangeHistory audit.");
        });
    }

    [Test]
    public async Task UpdateZone_WhenStaleRowVersion_Returns409ConcurrencyConflict()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchard.Id, "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var staleToken = Convert.ToBase64String(new byte[8]);
        var request = new UpdateZoneRequest("Khu Stale", CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04), staleToken);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zoneInDb = await verifyDb.Zones.AsNoTracking().FirstAsync(z => z.Id == zoneId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Update");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(zoneInDb.ZoneName, Is.EqualTo("Khu 1"), "Stale update must not mutate zone in DB.");
            Assert.That(audit, Is.Null, "Stale update must not record ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WithStaleRowVersion_Returns409ConflictAndZoneNotDeleted()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-DEL-STALE";
            var zone = Zone.Create(orchard.Id, "Khu Xoá Stale", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var staleToken = Uri.EscapeDataString(Convert.ToBase64String(new byte[8]));

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={staleToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(exists, Is.True, "Stale delete must not remove zone from DB.");
            Assert.That(audit, Is.Null, "Stale delete must not record ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenValidAndNoRowsOrHistory_Returns200AndRemovesZone()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-DEL";
            var zone = Zone.Create(orchard.Id, "Khu Sắp Xoá", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var deleteAudit = await verifyDb.ChangeHistories.FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(exists, Is.False);
            Assert.That(deleteAudit, Is.Not.Null);
            Assert.That(deleteAudit!.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasPlantingRows_Returns409CannotDeleteWithRows()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-ROW";
            var zone = Zone.Create(orchard.Id, "Khu Có Luống", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            var rowLegacyCode = "ROW-01";
            var row = PlantingRow.Create(zoneId, "Hàng Cam 1", CreateNtsLineString(105.71, 10.01, 105.72, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithRows.Code));
            Assert.That(exists, Is.True, "Rejected delete must keep zone in DB.");
            Assert.That(audit, Is.Null, "Rejected delete must not record ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasAssociatedHistory_Returns409CannotDeleteWithHistory()
    {
        // Arrange
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-HIST";
            var zone = Zone.Create(orchard.Id, "Khu Có Lịch Sử", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            var history = ChangeHistory.Create(
                "Zone",
                zoneId,
                "Create",
                changedFields: "All",
                oldValues: null,
                newValues: "{}",
                reason: "Audit tạo ban đầu",
                changedBy: ownerId,
                actorType: ActorType.User,
                changedAt: DateTimeOffset.UtcNow);
            db.ChangeHistories.Add(history);
            await db.SaveChangesAsync();
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with ChangeHistory must not be deleted.");
            Assert.That(audit, Is.Null, "Rejected delete must not write Delete ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasOperationalExpense_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid expenseId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-EXP";
            var zone = Zone.Create(orchard.Id, "Khu Có Chi Phí", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            var expenseResult = OperationalExpense.Create(
                orchard.Id,
                new DateOnly(2026, 10, 30),
                250000m,
                ExpenseCategory.Other,
                relatedZoneId: zoneId,
                relatedZone: zone);
            Assert.That(expenseResult.IsSuccess, Is.True, expenseResult.Error.Description);
            var expense = expenseResult.Value;
            db.OperationalExpenses.Add(expense);
            await db.SaveChangesAsync();
            expenseId = expense.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifyExpense = await verifyDb.OperationalExpenses.AsNoTracking().FirstAsync(e => e.Id == expenseId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert - Verifies that SQL Server OnDelete SetNull does NOT bypass the application deletion guard
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with OperationalExpense must not be deleted.");
            Assert.That(verifyExpense.RelatedZoneId, Is.EqualTo(zoneId), "OperationalExpense.RelatedZoneId must not be set to null by database DeleteBehavior.SetNull.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasFinding_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid findingId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-FIND";
            var zone = Zone.Create(orchard.Id, "Khu Có Ghi Nhận", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            var finding = Finding.Create(
                orchard.Id,
                new DateOnly(2026, 10, 30),
                InspectionScope.Zone,
                "Phát hiện rầy nâu",
                affectedZoneId: zoneId,
                affectedZone: zone).Value;
            db.Findings.Add(finding);
            await db.SaveChangesAsync();
            findingId = finding.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifyFinding = await verifyDb.Findings.AsNoTracking().FirstAsync(f => f.Id == findingId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with Finding must not be deleted.");
            Assert.That(verifyFinding.AffectedZoneId, Is.EqualTo(zoneId), "Finding.AffectedZoneId must be preserved.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasInspectionResult_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid inspectionId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-INSP";
            var zone = Zone.Create(orchard.Id, "Khu Có Giám Sát", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            var inspection = InspectionResult.Create(
                orchard.Id,
                new DateOnly(2026, 10, 30),
                InspectionScope.Zone,
                InspectionOutcome.NoAbnormality,
                new DateOnly(2026, 10, 30),
                targetZoneId: zoneId,
                targetZone: zone).Value;
            db.InspectionResults.Add(inspection);
            await db.SaveChangesAsync();
            inspectionId = inspection.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifyInspection = await verifyDb.InspectionResults.AsNoTracking().FirstAsync(i => i.Id == inspectionId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with InspectionResult must not be deleted.");
            Assert.That(verifyInspection.TargetZoneId, Is.EqualTo(zoneId), "InspectionResult.TargetZoneId must be preserved.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasCropSeason_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid seasonId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(orchard.Id, "Khu Có Mùa Vụ", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruitType.Id, "Da Xanh");
            db.Zones.Add(zone);
            db.FruitTypes.Add(fruitType);
            db.Varieties.Add(variety);
#if !NAME_KEY_DROP
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-CROP";
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, new DateOnly(2026, 10, 30), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
            var sStage = lStage.AddSeasonalStage(1, "Ra hoa").Value;
            db.VarietyLifecycles.Add(lifecycle);

            var season = CropSeason.Create(
                zone.Id,
                variety.Id,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Vụ Mùa 2026",
                new DateOnly(2026, 10, 30),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            db.CropSeasons.Add(season);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
            seasonId = season.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifySeason = await verifyDb.CropSeasons.AsNoTracking().FirstAsync(s => s.Id == seasonId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with CropSeason must not be deleted.");
            Assert.That(verifySeason.ZoneId, Is.EqualTo(zoneId), "CropSeason.ZoneId must be preserved.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasCareTask_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid careTaskId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-TASK";
            var zone = Zone.Create(orchard.Id, "Khu Có Công Việc", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            var otherZoneLegacyCode = "ZN-OTHER";
            var otherZone = Zone.Create(orchard.Id, "Khu Tham Chiếu", CreateNtsPolygon(105.75, 10.01, 105.78, 10.04));
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            db.Zones.Add(otherZone);
            db.Entry(otherZone).SetLegacyCatalogCode("ZoneCode", otherZoneLegacyCode);

            // Create finding linked to otherZone (Scope = Zone, affectedZoneId = otherZone.Id)
            var finding = Finding.Create(
                orchard.Id,
                new DateOnly(2026, 10, 30),
                InspectionScope.Zone,
                "Sâu vẽ bùa diện tích khu tham chiếu",
                affectedZoneId: otherZone.Id,
                affectedZone: otherZone).Value;
            db.Findings.Add(finding);

            // Create corrective care task targeting zone (targetZoneId = zone.Id), completely isolating CareTask on zone without CropSeason or Finding on zone
            var careTask = CareTask.CreateCorrective(
                orchard.Id,
                finding.Id,
                "Phun xử lý cục bộ",
                CareTaskTargetScope.Zone,
                executionDate: new DateOnly(2026, 10, 30),
                finding: finding,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            db.CareTasks.Add(careTask);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
            careTaskId = careTask.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifyCareTask = await verifyDb.CareTasks.AsNoTracking().FirstAsync(t => t.Id == careTaskId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert - CareTask on zoneId blocks zone deletion in complete isolation from CropSeason
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with CareTask must not be deleted.");
            Assert.That(verifyCareTask.TargetZoneId, Is.EqualTo(zoneId), "CareTask.TargetZoneId must be preserved.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasRevenueTransaction_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        // Note: Under domain rules (RevenueTransaction.cs:106–109), RevenueTransaction requires cropSeason.ZoneId == zoneId.
        // Therefore, any zone with RevenueTransaction inherently has a CropSeason on that zone.
        // ZoneRepository.HasAssociatedHistoryAsync checks CropSeasons first, triggering deletion rejection and preserving all records.
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid revenueId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(orchard.Id, "Khu Có Giao Dịch", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruitType.Id, "Cát Chu");
            db.Zones.Add(zone);
            db.FruitTypes.Add(fruitType);
            db.Varieties.Add(variety);
#if !NAME_KEY_DROP
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-REV";
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, new DateOnly(2026, 10, 30), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
            var sStage = lStage.AddSeasonalStage(1, "Ra hoa").Value;
            db.VarietyLifecycles.Add(lifecycle);

            var season = CropSeason.Create(
                zone.Id,
                variety.Id,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Vụ Xoài 2026",
                new DateOnly(2026, 10, 30),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            db.CropSeasons.Add(season);

            var revenue = RevenueTransaction.Create(
                season.Id,
                zone.Id,
                RevenueSource.DirectWholesale,
                5000000m,
                new DateOnly(2026, 10, 30),
                season).Value;
            db.RevenueTransactions.Add(revenue);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
            revenueId = revenue.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifyRevenue = await verifyDb.RevenueTransactions.AsNoTracking().FirstAsync(r => r.Id == revenueId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with RevenueTransaction must not be deleted.");
            Assert.That(verifyRevenue.ZoneId, Is.EqualTo(zoneId), "RevenueTransaction.ZoneId must be preserved.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasHarvestRecord_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        // Note: Under domain rules (HarvestRecord.cs:97–100), HarvestRecord requires cropSeason.ZoneId == zoneId.
        // Therefore, any zone with HarvestRecord inherently has a CropSeason on that zone.
        // ZoneRepository.HasAssociatedHistoryAsync checks CropSeasons first, triggering deletion rejection and preserving all records.
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid harvestId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(orchard.Id, "Khu Có Thu Hoạch", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruitType.Id, "An Phước");
            db.Zones.Add(zone);
            db.FruitTypes.Add(fruitType);
            db.Varieties.Add(variety);
#if !NAME_KEY_DROP
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-HARV";
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, new DateOnly(2026, 10, 30), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
            var sStage = lStage.AddSeasonalStage(1, "Ra hoa").Value;
            db.VarietyLifecycles.Add(lifecycle);

            var season = CropSeason.Create(
                zone.Id,
                variety.Id,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Vụ Mận 2026",
                new DateOnly(2026, 10, 30),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            db.CropSeasons.Add(season);

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Kilogram", "KG");
            db.Units.Add(unit);

            var harvest = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                new DateOnly(2026, 10, 30),
                300m,
                season).Value;
            db.HarvestRecords.Add(harvest);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
            harvestId = harvest.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifyHarvest = await verifyDb.HarvestRecords.AsNoTracking().FirstAsync(h => h.Id == harvestId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with HarvestRecord must not be deleted.");
            Assert.That(verifyHarvest.ZoneId, Is.EqualTo(zoneId), "HarvestRecord.ZoneId must be preserved.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task DeleteZone_WhenZoneHasDeliveryLot_Returns409CannotDeleteWithHistoryAndPreservesData()
    {
        // Arrange
        // Note: Under domain rules (DeliveryLot.cs:153–156), DeliveryLot requires cropSeason.ZoneId == zoneId.
        // Therefore, any zone with DeliveryLot inherently has a CropSeason on that zone.
        // ZoneRepository.HasAssociatedHistoryAsync checks CropSeasons first, triggering deletion rejection and preserving all records.
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        Guid deliveryLotId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(orchard.Id, "Khu Có Lô Giao", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruitType.Id, "Xuồng");
            db.Zones.Add(zone);
            db.FruitTypes.Add(fruitType);
            db.Varieties.Add(variety);
#if !NAME_KEY_DROP
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-LOT";
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, new DateOnly(2026, 10, 30), 1).Value;
            var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
            var sStage = lStage.AddSeasonalStage(1, "Ra hoa").Value;
            db.VarietyLifecycles.Add(lifecycle);

            var season = CropSeason.Create(
                zone.Id,
                variety.Id,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                "Vụ Nhãn 2026",
                new DateOnly(2026, 10, 30),
                baselineLifecycle: lifecycle,
                zone: zone).Value;
            db.CropSeasons.Add(season);

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Kilogram", "KG");
            db.Units.Add(unit);

            var contract = OutputContract.Create($"HD-{Guid.NewGuid():N}"[..12], "Công ty Xuất khẩu", new DateOnly(2026, 10, 30), new DateOnly(2027, 4, 30)).Value;
            var contractItem = contract.AddItem(fruitType.Id, unit.Id, "GlobalGAP", 500m, 35000m, new DateOnly(2027, 1, 30), variety.Id).Value;
            db.OutputContracts.Add(contract);

            var supplyRequest = OrchardSupplyRequest.Create(contract.Id, $"YCCU-{Guid.NewGuid():N}"[..12]).Value;
            var requestItem = supplyRequest.AddItem(contractItem.Id, 500m, "GlobalGAP", new DateOnly(2026, 11, 10), new DateOnly(2026, 12, 30)).Value;
            db.OrchardSupplyRequests.Add(supplyRequest);

            var allocation = ContractAllocation.Create(orchard.Id, requestItem.Id, 250m, new DateOnly(2026, 10, 30)).Value;
            db.ContractAllocations.Add(allocation);

            var deliveryLot = DeliveryLot.Create(
                $"LOT-{Guid.NewGuid():N}"[..12],
                orchard.Id,
                requestItem.Id,
                season.Id,
                zone.Id,
                new DateOnly(2026, 10, 30),
                150m,
                DateTimeOffset.UtcNow,
                season,
                zone,
                contract,
                requestItem,
                contractItem,
                "Orchard collection point",
                allocation).Value;
            db.DeliveryLots.Add(deliveryLot);

            await db.SaveChangesAsync();
            zoneId = zone.Id;
            deliveryLotId = deliveryLot.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(zoneDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AnyAsync(z => z.Id == zoneId);
        var verifyDeliveryLot = await verifyDb.DeliveryLots.AsNoTracking().FirstAsync(l => l.Id == deliveryLotId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking().FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
            Assert.That(exists, Is.True, "Zone with DeliveryLot must not be deleted.");
            Assert.That(verifyDeliveryLot.ZoneId, Is.EqualTo(zoneId), "DeliveryLot.ZoneId must be preserved.");
            Assert.That(audit, Is.Null, "Rejected delete must not write ChangeHistory audit.");
        });
    }

    [Test]
    public async Task GetAllZones_WhenUnauthenticated_Returns401Unauthorized()
    {
        var (_, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var response = await _client.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
        });
    }

    [Test]
    public async Task GetAllZones_WhenAdminRole_Returns403Forbidden()
    {
        var (_, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (adminToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/orchards/{orchard.Id}/zones/all");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
        });
    }

    [Test]
    public async Task GetAllZones_WhenOrchardIdIsEmptyGuid_Returns400ValidationError()
    {
        var (client, _, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var response = await client.GetAsync($"/api/orchards/{Guid.Empty}/zones/all");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            var validationErrors = problem!.RootElement.GetProperty("validationErrors");
            Assert.That(validationErrors.EnumerateArray().Any(e =>
                e.GetProperty("code").GetString() == ZoneValidationCodes.OrchardIdRequired), Is.True);
        });
    }

    [Test]
    public async Task GetAllZones_WhenOrchardNotFoundOrOwnedByAnotherOwner_Returns404MemberOrchardNotFound()
    {
        var (ownerAClient, orchardA, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (ownerBClient, _, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var missingResponse = await ownerAClient.GetAsync($"/api/orchards/{Guid.NewGuid()}/zones/all");
        var missingProblem = await missingResponse.Content.ReadFromJsonAsync<JsonDocument>();

        var idorResponse = await ownerBClient.GetAsync($"/api/orchards/{orchardA.Id}/zones/all");
        var idorProblem = await idorResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(missingResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingProblem!.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(MemberOrchardErrors.NotFound(Guid.Empty).Code));

            Assert.That(idorResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(idorProblem!.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(MemberOrchardErrors.NotFound(orchardA.Id).Code));
        });
    }

    [Test]
    public async Task GetAllZones_WhenOrchardHasZeroZones_Returns200WithEmptyItems()
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Items, Is.Empty);
        });
    }

    [Test]
    public async Task GetAllZones_WhenOrchardHasNoBoundaryAndZeroZones_Returns200WithEmptyItems()
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);

        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Items, Is.Empty);
        });
    }

    [Test]
    public async Task GetAllZones_WhenZoneHasInteriorRings_PreservesExactDoubleCoordinatesHolesClosureAndMatchesPersistedRowVersion()
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var shellCoords = new[]
        {
            new Coordinate(105.71000001, 10.01000001),
            new Coordinate(105.79000001, 10.01000001),
            new Coordinate(105.79000001, 10.09000001),
            new Coordinate(105.71000001, 10.09000001),
            new Coordinate(105.71000001, 10.01000001)
        };
        var holeCoords = new[]
        {
            new Coordinate(105.73000001, 10.03000001),
            new Coordinate(105.77000001, 10.03000001),
            new Coordinate(105.77000001, 10.07000001),
            new Coordinate(105.73000001, 10.07000001),
            new Coordinate(105.73000001, 10.03000001)
        };
        var shell = GeometryFactory.CreateLinearRing(shellCoords);
        var holes = new[] { GeometryFactory.CreateLinearRing(holeCoords) };
        var polygonWithHole = GeometryFactory.CreatePolygon(shell, holes);
        Assert.That(polygonWithHole.IsValid, Is.True, "Constructed polygon with interior ring must be OGC valid.");

        Guid createdZoneId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-HOLE-01";
            var zone = Zone.Create(orchard.Id, "Khu Có Lỗ Thủng", polygonWithHole);
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await db.SaveChangesAsync();
            createdZoneId = zone.Id;
        }

        string expectedRowVersionBase64;
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persisted = await db.Zones.AsNoTracking().SingleAsync(z => z.Id == createdZoneId);
            expectedRowVersionBase64 = Convert.ToBase64String(persisted.RowVersion);
        }

        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Items, Has.Count.EqualTo(1));

            var item = dto.Items[0];
            Assert.That(item.ZoneName, Is.EqualTo("Khu Có Lỗ Thủng"));
            Assert.That(item.ZonePolygon.Type, Is.EqualTo("Polygon"));
            Assert.That(item.ZonePolygon.Coordinates, Has.Length.EqualTo(2), "Must contain outer shell and 1 interior hole ring.");

            // Closure point assertions
            Assert.That(item.ZonePolygon.Coordinates[0][^1][0], Is.EqualTo(item.ZonePolygon.Coordinates[0][0][0]));
            Assert.That(item.ZonePolygon.Coordinates[0][^1][1], Is.EqualTo(item.ZonePolygon.Coordinates[0][0][1]));
            Assert.That(item.ZonePolygon.Coordinates[1][^1][0], Is.EqualTo(item.ZonePolygon.Coordinates[1][0][0]));
            Assert.That(item.ZonePolygon.Coordinates[1][^1][1], Is.EqualTo(item.ZonePolygon.Coordinates[1][0][1]));

            // Exact double coordinates assertions
            Assert.That(item.ZonePolygon.Coordinates[0][0][0], Is.EqualTo(105.71000001));
            Assert.That(item.ZonePolygon.Coordinates[0][0][1], Is.EqualTo(10.01000001));
            Assert.That(item.ZonePolygon.Coordinates[1][0][0], Is.EqualTo(105.73000001));
            Assert.That(item.ZonePolygon.Coordinates[1][0][1], Is.EqualTo(10.03000001));

            // Matching persisted entity's own RowVersion
            Assert.That(item.RowVersion, Is.EqualTo(expectedRowVersionBase64), "Returned RowVersion must match the persisted entity's own RowVersion.");
        });
    }

    [Test]
    public async Task GetAllZones_WhenOrchardHasMoreThan10Zones_SortsByNameInsteadOfLegacyCode()
    {
        const int zoneCount = 12;
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = zoneCount; i >= 1; i--)
            {
                var col = (i - 1) % 4;
                var row = (i - 1) / 4;
                var minLon = 105.705 + (col * 0.02);
                var minLat = 10.005 + (row * 0.02);
                var polygon = CreateNtsPolygon(minLon, minLat, minLon + 0.01, minLat + 0.01);
                // Reverse the code order so a regression to sorting by code cannot satisfy the name assertion.
                var legacyCode = $"ZN-{zoneCount + 1 - i:D2}";
                db.Zones.Add(Zone.Create(orchard.Id, $"Khu {i:D2}", polygon)).SetLegacyCatalogCode("ZoneCode", legacyCode);
            }

            await db.SaveChangesAsync();
        }

        using var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Items, Has.Count.EqualTo(zoneCount));
            Assert.That(dto.Items.Select(z => z.ZoneName), Is.EqualTo(
                Enumerable.Range(1, zoneCount).Select(i => $"Khu {i:D2}")));
            Assert.That(dto.Items.All(z => !string.IsNullOrWhiteSpace(z.RowVersion)), Is.True);
            Assert.That(dto.Items.All(z => z.ZonePolygon.Type == "Polygon" && z.ZonePolygon.Coordinates.Length == 1), Is.True);
        });
    }

    [Test]
    public async Task GetAllZones_WhenDistinctNameKeysTieUnderSqlCollation_SortsById()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var (ownerClient, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var first = Zone.Create(orchard.Id, "Zone A", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03));
        var second = Zone.Create(orchard.Id, "Zone Ａ", CreateNtsPolygon(105.74, 10.01, 105.76, 10.03));
        var bySqlId = new[] { first, second }.OrderBy(zone => new System.Data.SqlTypes.SqlGuid(zone.Id)).ToArray();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var highIdEntry = await db.Zones.AddAsync(bySqlId[1], ct);
            highIdEntry.SetLegacyCatalogCode("ZoneCode", "ZN-TIE-01");
            var lowIdEntry = await db.Zones.AddAsync(bySqlId[0], ct);
            lowIdEntry.SetLegacyCatalogCode("ZoneCode", "ZN-TIE-02");
            await db.SaveChangesAsync(ct);

            var validTie = await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value]
                FROM dbo.Zones AS a CROSS JOIN dbo.Zones AS b
                WHERE a.Id = {first.Id} AND b.Id = {second.Id}
                    AND a.ZoneName = b.ZoneName
                    AND a.NormalizedNameKey <> b.NormalizedNameKey
                """).SingleAsync(ct);
            Assert.That(validTie, Is.EqualTo(1), "Seed names must tie under the persisted ZoneName collation and have distinct stored keys.");
        }

        var order = new ZoneListOrderInterceptor();
        await using var observedFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(order)));
        using var client = observedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = ownerClient.DefaultRequestHeaders.Authorization;
        using var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/all", ct);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(JsonOptions, ct);
        Assert.That(dto, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dto!.Items.Select(zone => zone.Id), Is.EqualTo(bySqlId.Select(zone => zone.Id)));
            Assert.That(order.ProjectionSql, Does.Match(@"ORDER BY \[\w+\]\.\[ZoneName\], \[\w+\]\.\[Id\]\s*;?\s*$"),
                "The projection must request the ID tie-break rather than relying on the current access path.");
        }
    }

    private sealed class ZoneListOrderInterceptor : DbCommandInterceptor
    {
        public string? ProjectionSql { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[ZonePolygon]", StringComparison.Ordinal) &&
                command.CommandText.Contains("[RowVersion]", StringComparison.Ordinal))
            {
                ProjectionSql = command.CommandText;
            }

            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    [Test]
    public async Task GetAllZones_WhenZoneCountEquals250AndTotalPointsEquals20000_Returns200Ok()
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < ZoneMapReadPolicy.MaxZonesPerOrchardMapRead; i++)
            {
                var col = i % 25;
                var row = i / 25;
                var centerLon = 105.705 + (col * 0.0035);
                var centerLat = 10.005 + (row * 0.0085);
                var polygon = CreateValidCirclePolygon(centerLon, centerLat, radius: 0.001, totalSqlPoints: 80);
                db.Zones.Add(Zone.Create(orchard.Id, $"Khu {i + 1:D3}", polygon)).SetLegacyCatalogCode("ZoneCode", ($"ZN-{i + 1:D3}").Trim().ToUpperInvariant());
            }

            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Items, Has.Count.EqualTo(ZoneMapReadPolicy.MaxZonesPerOrchardMapRead));
            Assert.That(dto.Items.Sum(z => z.ZonePolygon.Coordinates[0].Length),
                Is.EqualTo(ZoneMapReadPolicy.MaxTotalPolygonPointsPerOrchardMapRead));
        });
    }

    [Test]
    public async Task GetAllZones_WhenZoneCountEquals251_Returns409MapReadLimitExceeded()
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var ownerToken = client.DefaultRequestHeaders.Authorization!.Parameter!;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < ZoneMapReadPolicy.MaxZonesPerOrchardMapRead + 1; i++)
            {
                var col = i % 26;
                var row = i / 26;
                var minLon = 105.702 + (col * 0.0035);
                var minLat = 10.002 + (row * 0.0085);
                var polygon = CreateNtsPolygon(minLon, minLat, minLon + 0.002, minLat + 0.002);
                db.Zones.Add(Zone.Create(orchard.Id, $"Khu {i + 1:D3}", polygon)).SetLegacyCatalogCode("ZoneCode", ($"ZN-{i + 1:D3}").Trim().ToUpperInvariant());
            }

            await db.SaveChangesAsync();
        }

        var interceptor = new RawPolygonProjectionMonitoringInterceptor();
        await using var monitoredFactory = CreateFactoryWithInterceptor(interceptor);
        using var monitoredClient = monitoredFactory.CreateClient();
        monitoredClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var response = await monitoredClient.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(ZoneErrors.MapReadLimitExceeded.Code));
            Assert.That(interceptor.ScalarCheckExecuted, Is.True,
                "Scalar check query with STNumPoints must execute before materialization.");
            Assert.That(interceptor.RawPolygonProjectionExecuted, Is.False,
                "Raw polygon projection query must NOT be executed when zone count exceeds budget.");
        });
    }

    [Test]
    public async Task GetAllZones_WhenTotalPointsEquals20001WithValidGeometry_Returns409MapReadLimitExceeded()
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var ownerToken = client.DefaultRequestHeaders.Authorization!.Parameter!;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 20; i++)
            {
                var col = i % 5;
                var row = i / 5;
                var centerLon = 105.71 + (col * 0.018);
                var centerLat = 10.01 + (row * 0.02);
                var pointCount = i == 19 ? 1001 : 1000;
                var polygon = CreateValidCirclePolygon(centerLon, centerLat, radius: 0.004, totalSqlPoints: pointCount);
                Assert.That(polygon.IsValid, Is.True, $"Generated {pointCount}-point polygon must be OGC valid.");
                db.Zones.Add(Zone.Create(orchard.Id, $"Khu Đa Đỉnh {i + 1:D2}", polygon)).SetLegacyCatalogCode("ZoneCode", ($"ZN-PT-{i + 1:D2}").Trim().ToUpperInvariant());
            }

            await db.SaveChangesAsync();
        }

        var interceptor = new RawPolygonProjectionMonitoringInterceptor();
        await using var monitoredFactory = CreateFactoryWithInterceptor(interceptor);
        using var monitoredClient = monitoredFactory.CreateClient();
        monitoredClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var response = await monitoredClient.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(ZoneErrors.MapReadLimitExceeded.Code));
            Assert.That(interceptor.ScalarCheckExecuted, Is.True,
                "Scalar check query with STNumPoints must execute before materialization.");
            Assert.That(interceptor.RawPolygonProjectionExecuted, Is.False,
                "Raw polygon projection query must NOT be executed when total points exceed budget.");
        });
    }

    [Test]
    public async Task GetAllZones_WhenByteBudgetGuardRejectsPayloadViaDiSeam_Returns409MapReadLimitExceeded()
    {
        // Note per Approval Instruction 2: A SQL-valid persisted dataset within ZoneCount <= 250 and
        // TotalPoints <= 20,000 reaches ~1.1-1.25 MiB (below 1,572,864 bytes). Exact 1,572,863 / 1,572,864 / 1,572,865
        // byte boundaries are verified in ZoneMapPayloadBudgetGuardTests; this integration test verifies the HTTP 409
        // ProblemDetails response mapping when IZoneMapPayloadBudgetGuard rejects the payload via a test DI seam.
        var (ownerClient, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var ownerToken = ownerClient.DefaultRequestHeaders.Authorization!.Parameter!;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Zones.Add(Zone.Create(orchard.Id, "Khu Kiểm Tra Byte Seam", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04))).SetLegacyCatalogCode("ZoneCode", "ZN-BYTE-01");
            await db.SaveChangesAsync();
        }

        await using var seamFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IZoneMapPayloadBudgetGuard>();
                services.AddSingleton<IZoneMapPayloadBudgetGuard>(new RejectingZoneMapPayloadBudgetGuard());
            });
        });

        using var seamClient = seamFactory.CreateClient();
        seamClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var response = await seamClient.GetAsync($"/api/orchards/{orchard.Id}/zones/all");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(ZoneErrors.MapReadLimitExceeded.Code));
        });
    }

    [Test]
    public async Task GetAllZones_UnderSerializableTransaction_HoldsCoherentSnapshotAgainstConcurrentInsert()
    {
        var (ownerClient, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var ownerToken = ownerClient.DefaultRequestHeaders.Authorization!.Parameter!;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Zones.Add(Zone.Create(orchard.Id, "Khu Snapshot 1", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03))).SetLegacyCatalogCode("ZoneCode", "ZN-SNAP-01");
            db.Zones.Add(Zone.Create(orchard.Id, "Khu Snapshot 2", CreateNtsPolygon(105.74, 10.01, 105.76, 10.03))).SetLegacyCatalogCode("ZoneCode", "ZN-SNAP-02");
            await db.SaveChangesAsync();
        }

        var gateInterceptor = new SerializableReadGateInterceptor();
        await using var gatedFactory = CreateFactoryWithInterceptor(gateInterceptor);

        using var gatedClient = gatedFactory.CreateClient();
        gatedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var readTask = gatedClient.GetAsync($"/api/orchards/{orchard.Id}/zones/all");

        await gateInterceptor.ScalarCheckCompleted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var insertStartedInterceptor = new InsertCommandExecutingInterceptor();
        var concurrentInsertTask = Task.Run(async () =>
        {
            using var writerScope = _factory.Services.CreateScope();
            var config = writerScope.ServiceProvider.GetRequiredService<IConfiguration>();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(config.GetConnectionString("DefaultConnection"), sql => sql.UseNetTopologySuite())
                .AddInterceptors(insertStartedInterceptor)
                .Options;

            await using var writerDb = new ApplicationDbContext(options);
            writerDb.Zones.Add(Zone.Create(orchard.Id, "Khu Chèn Đồng Thời", CreateNtsPolygon(105.71, 10.05, 105.73, 10.07))).SetLegacyCatalogCode("ZoneCode", "ZN-SNAP-03");
            await writerDb.SaveChangesAsync();
        });

        await insertStartedInterceptor.InsertExecuting.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var blockedByReaderLock = false;
        using (var monitorScope = _factory.Services.CreateScope())
        {
            var config = monitorScope.ServiceProvider.GetRequiredService<IConfiguration>();
            var connectionString = config.GetConnectionString("DefaultConnection");
            await using var monitorConn = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
            await monitorConn.OpenAsync();
            await using var checkCmd = monitorConn.CreateCommand();
            checkCmd.CommandText = """
                SELECT COUNT(1)
                FROM sys.dm_os_waiting_tasks
                WHERE session_id = @writerSpid
                  AND blocking_session_id = @readerSpid
                  AND wait_type LIKE 'LCK_M_%'
                """;
            checkCmd.Parameters.AddWithValue("@writerSpid", insertStartedInterceptor.WriterSpid);
            checkCmd.Parameters.AddWithValue("@readerSpid", gateInterceptor.ReaderSpid);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromSeconds(5))
            {
                var count = (int)(await checkCmd.ExecuteScalarAsync())!;
                if (count > 0)
                {
                    blockedByReaderLock = true;
                    break;
                }
                await Task.Yield();
            }
        }

        var insertCompletedBeforeReadRelease = concurrentInsertTask.IsCompleted;

        gateInterceptor.ReleaseMaterialization.TrySetResult(true);

        var readResponse = await readTask.WaitAsync(TimeSpan.FromSeconds(10));
        var readDto = await readResponse.Content.ReadFromJsonAsync<ZoneMapListResponse>(JsonOptions);
        await concurrentInsertTask.WaitAsync(TimeSpan.FromSeconds(10));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyQueries = verifyScope.ServiceProvider.GetRequiredService<IOrchardQueries>();
        var postInsertResult = await verifyQueries.GetAllZonesAsync(orchard.Id, ownerId);

        Assert.Multiple(() =>
        {
            Assert.That(gateInterceptor.CapturedIsolationLevel, Is.EqualTo(IsolationLevel.Serializable),
                "GetAllZonesAsync must execute inside a transaction with IsolationLevel.Serializable.");
            Assert.That(blockedByReaderLock, Is.True,
                "SQL Server must actively register the concurrent Zone insert as blocked by the reader's Serializable lock in sys.dm_os_waiting_tasks.");
            Assert.That(insertCompletedBeforeReadRelease, Is.False,
                "Serializable range lock must hold the concurrent Zone insert until the read snapshot completes.");
            Assert.That(readResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(readDto, Is.Not.Null);
            Assert.That(readDto!.Items, Has.Count.EqualTo(2),
                "The in-flight Serializable read must observe the coherent 2-zone snapshot matching its scalar check.");
            Assert.That(postInsertResult.IsSuccess, Is.True);
            Assert.That(postInsertResult.Value.Items, Has.Count.EqualTo(3),
                "After the Serializable read commits, the concurrent insert completes and a subsequent read sees all 3 zones.");
        });
    }

    [Test]
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    public async Task CreateZone_WhenConcurrentNamesNormalizeToSameKey_OnlyWinnerPersistsWithAudit()
#else
    public async Task CreateZone_WhenConcurrentAutoCreateWithOmittedZoneCodeOnSameOrchard_SucceedsWithDistinctGeneratedCodes()
#endif
    {
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using var content1 = new StringContent(
            """
            {
              "zoneName": "Khu Đồng Thời Cùng Tên",
              "zonePolygon": {
                "type": "Polygon",
                "coordinates": [[[105.71, 10.01], [105.73, 10.01], [105.73, 10.03], [105.71, 10.03], [105.71, 10.01]]]
              }
            }
            """,
            Encoding.UTF8,
            "application/json");

        using var content2 = new StringContent(
            """
            {
              "zoneName": "Khu Đồng Thời Cùng Tên",
              "zonePolygon": {
                "type": "Polygon",
                "coordinates": [[[105.74, 10.01], [105.76, 10.01], [105.76, 10.03], [105.74, 10.03], [105.74, 10.01]]]
              }
            }
            """,
            Encoding.UTF8,
            "application/json");

        var task1 = client.PostAsync($"/api/orchards/{orchard.Id}/zones", content1);
        var task2 = client.PostAsync($"/api/orchards/{orchard.Id}/zones", content2);

        var responses = await Task.WhenAll(task1, task2);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        HttpStatusCode[] expectedStatuses = [HttpStatusCode.Created, HttpStatusCode.Conflict];
        Assert.That(responses.Select(response => response.StatusCode), Is.EquivalentTo(expectedStatuses));
        using var created = responses.Single(response => response.StatusCode == HttpStatusCode.Created);
        using var conflict = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
        var winner = await created.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        using var problem = await conflict.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.NameAlreadyExists.Code));
        Assert.That(winner, Is.Not.Null);
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await verifyDb.Zones.SingleAsync(z => z.MemberOrchardId == orchard.Id);
        var histories = await verifyDb.ChangeHistories.Where(h =>
            h.EntityType == nameof(Zone) && h.ChangedBy == ownerId && h.Action == "Create").ToListAsync();
        Assert.That(histories, Has.Count.EqualTo(1));
        var audit = histories.Single();
        using var snapshot = JsonDocument.Parse(audit.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Id, Is.EqualTo(winner!.Id));
            verifyDb.Entry(persisted).AssertV1NameKey("Khu Đồng Thời Cùng Tên");
            Assert.That(audit.EntityId, Is.EqualTo(persisted.Id));
#if NAME_KEY_DROP
            Assert.That(snapshot.RootElement.TryGetProperty("ZoneCode", out _), Is.False);
#else
            Assert.That(snapshot.RootElement.TryGetProperty("ZoneCode", out _), Is.True);
#endif
        });
#else
        var dto1 = await responses[0].Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);
        var dto2 = await responses[1].Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedZones = await verifyDb.Zones.AsNoTracking()
            .Where(z => z.MemberOrchardId == orchard.Id && (z.Id == dto1!.Id || z.Id == dto2!.Id))
            .Select(z => EF.Property<string>(z, "ZoneCode")).ToListAsync();
        var histories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Zone" && (h.EntityId == dto1!.Id || h.EntityId == dto2!.Id) && h.Action == "Create")
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(responses[0].StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(responses[1].StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(dto1, Is.Not.Null);
            Assert.That(dto2, Is.Not.Null);
            Assert.That(persistedZones.All(code => Regex.IsMatch(code, "^ZN-[0-9A-F]{32}$")), Is.True);
            Assert.That(persistedZones, Is.Unique);
            Assert.That(persistedZones, Has.Count.EqualTo(2));
            Assert.That(histories, Has.Count.EqualTo(2));
        });
#endif
    }

    [Test]
    public async Task CreateZone_WhenZoneCodeOmittedOrNull_GeneratesUppercaseHexCodeAndPersistsAudit()
    {
        var (client, orchard, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using var omittedJsonContent = new StringContent(
            """
            {
              "zoneName": "Khu Tự Sinh Khi Bỏ Qua ZoneCode",
              "zonePolygon": {
                "type": "Polygon",
                "coordinates": [[[105.71, 10.01], [105.73, 10.01], [105.73, 10.03], [105.71, 10.03], [105.71, 10.01]]]
              }
            }
            """,
            Encoding.UTF8,
            "application/json");

        var omittedResponse = await client.PostAsync($"/api/orchards/{orchard.Id}/zones", omittedJsonContent);
        var omittedDto = await omittedResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        var nullRequest = new
        {
            ZoneCode = (string?)null,
            ZoneName = "Zone with obsolete null code",
            ZonePolygon = CreateGeoJsonPolygon(105.74, 10.01, 105.76, 10.03)
        };

        var nullResponse = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", nullRequest);
        var nullDto = await nullResponse.Content.ReadFromJsonAsync<ZoneResponse>(JsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var omittedZone = await verifyDb.Zones.SingleAsync(z => z.Id == omittedDto!.Id);
        var nullZone = await verifyDb.Zones.SingleAsync(z => z.Id == nullDto!.Id);
#else
        var omittedCode = await verifyDb.Zones.Where(z => z.Id == omittedDto!.Id).Select(z => EF.Property<string>(z, "ZoneCode")).SingleAsync();
        var nullCode = await verifyDb.Zones.Where(z => z.Id == nullDto!.Id).Select(z => EF.Property<string>(z, "ZoneCode")).SingleAsync();
#endif
        var omittedHistory = await verifyDb.ChangeHistories.AsNoTracking()
            .FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == omittedDto!.Id && h.Action == "Create");
        var nullHistory = await verifyDb.ChangeHistories.AsNoTracking()
            .FirstOrDefaultAsync(h => h.EntityType == "Zone" && h.EntityId == nullDto!.Id && h.Action == "Create");

        Assert.Multiple(() =>
        {
            Assert.That(omittedResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(omittedDto, Is.Not.Null);
            Assert.That(omittedHistory, Is.Not.Null);
#if NAME_KEY_DROP
            verifyDb.Entry(omittedZone).AssertV1NameKey("Khu Tự Sinh Khi Bỏ Qua ZoneCode");
            using var omittedAudit = JsonDocument.Parse(omittedHistory!.NewValues!);
            Assert.That(omittedHistory.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(omittedAudit.RootElement.TryGetProperty("ZoneCode", out _), Is.False);
#else
            Assert.That(omittedCode, Has.Length.EqualTo(35));
            Assert.That(Regex.IsMatch(omittedCode, "^ZN-[0-9A-F]{32}$"), Is.True);
            Assert.That(omittedHistory!.NewValues, Does.Contain(omittedCode));
#endif

            Assert.That(nullResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(nullDto, Is.Not.Null);
            Assert.That(nullHistory, Is.Not.Null);
#if NAME_KEY_DROP
            verifyDb.Entry(nullZone).AssertV1NameKey(nullRequest.ZoneName);
            using var nullAudit = JsonDocument.Parse(nullHistory!.NewValues!);
            Assert.That(nullHistory.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(nullAudit.RootElement.TryGetProperty("ZoneCode", out _), Is.False);
#else
            Assert.That(nullCode, Has.Length.EqualTo(35));
            Assert.That(Regex.IsMatch(nullCode, "^ZN-[0-9A-F]{32}$"), Is.True);
            Assert.That(nullCode, Is.Not.EqualTo(omittedCode));
            Assert.That(nullHistory!.NewValues, Does.Contain(nullCode));
#endif
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ")]
    public async Task CreateZone_WhenObsoleteCodeIsPresent_IgnoresItsValue(string obsoleteCode)
    {
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var request = new
        {
            ZoneCode = obsoleteCode,
            ZoneName = "New zone",
            ZonePolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03)
        };

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(payload.RootElement.TryGetProperty("zoneCode", out _), Is.False);
        var zoneId = payload.RootElement.GetProperty("id").GetGuid();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var stored = await db.Zones.SingleAsync(z => z.Id == zoneId);
        db.Entry(stored).AssertV1NameKey(request.ZoneName);
#else
        var code = await db.Zones.Where(z => z.Id == zoneId).Select(z => EF.Property<string>(z, "ZoneCode")).SingleAsync();
        Assert.That(code, Does.Match("^ZN-[0-9A-F]{32}$").And.Not.EqualTo(obsoleteCode));
#endif
    }

    [Test]
#if NAME_KEY_DROP
    public async Task CreateZone_WhenConcurrentInsertTriggersSqlNameIndex_ReturnsNameConflictAndRollsBackAudit()
#else
    public async Task CreateZone_WhenConcurrentInsertTriggersSqlUniqueIndexOnZoneCode_Returns409ZoneCodeAlreadyExistsAndRollsBackAuditAtomically()
#endif
    {
        var (ownerClient, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var ownerToken = ownerClient.DefaultRequestHeaders.Authorization!.Parameter!;
        const string attemptName = "Khu Đua Unique Index";
#if NAME_KEY_DROP
        const string competitor = "KHU  ĐUA UNIQUE INDEX";
#else
        var candidate = Guid.NewGuid();
        var competitor = $"ZN-{candidate:N}".ToUpperInvariant();
#endif

        var raceInterceptor = new CompetingZoneInsertBeforeSaveInterceptor(
            _factory.Services,
            orchard.Id,
            competitor,
            CreateNtsPolygon(105.76, 10.06, 105.78, 10.08));

        await using var intercepted = CreateFactoryWithInterceptor(raceInterceptor);
#if NAME_KEY_DROP
        using var raceClient = intercepted.CreateClient();
#else
        await using var raceFactory = intercepted.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<Func<Guid>>(() => candidate)));

        using var raceClient = raceFactory.CreateClient();
#endif
        raceClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var request = new CreateZoneRequest(
            attemptName,
            CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03));

        var response = await raceClient.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zonesWithCode = await verifyDb.Zones.AsNoTracking()
#if NAME_KEY_DROP
            .Where(z => z.MemberOrchardId == orchard.Id)
#else
            .Where(z => z.MemberOrchardId == orchard.Id && EF.Property<string>(z, "ZoneCode") == competitor)
#endif
            .ToListAsync();
        var leakedHistories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "Zone" && h.Action == "Create" && h.NewValues != null && h.NewValues.Contains(attemptName))
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(raceInterceptor.Triggered, Is.True, "Competing Zone insert interceptor must have fired after handler pre-check.");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(),
#if NAME_KEY_DROP
                Is.EqualTo(ZoneErrors.NameAlreadyExists.Code));
            Assert.That(zonesWithCode.Single().ZoneName, Is.EqualTo(competitor));
#else
                Is.EqualTo(ZoneErrors.ZoneCodeAlreadyExists.Code));
#endif
            Assert.That(zonesWithCode, Has.Count.EqualTo(1), "Only the winning competing Zone row may exist.");
            Assert.That(leakedHistories, Is.Empty, "Failed Zone creation must atomically roll back its pending ChangeHistory row.");
        });
    }

#if NAME_KEY_DROP
    [Test]
    public async Task UnitOfWork_WhenOrchardNameIndexIsViolated_ReturnsOrchardNameConflict()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var suffix = Guid.NewGuid();
        var existing = MemberOrchard.Create($"Orchard {suffix:N}", "Original address");
        var duplicate = MemberOrchard.Create($"ORCHARD  {suffix:N}", "Competing address");

        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.MemberOrchards.Add(existing);
            await db.SaveChangesAsync(ct);
        }

        using var actScope = _factory.Services.CreateScope();
        var repository = actScope.ServiceProvider.GetRequiredService<IMemberOrchardRepository>();
        var uow = actScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await repository.AddAsync(duplicate, ct);
        var result = await uow.SaveChangesAsync(ct);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NameAlreadyExists.Code));
            Assert.That(result.Error.Code, Is.Not.EqualTo(ZoneErrors.NameAlreadyExists.Code));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await verifyDb.MemberOrchards.AsNoTracking()
            .SingleAsync(o => o.Id == existing.Id || o.Id == duplicate.Id, ct);
        Assert.That(persisted.Id, Is.EqualTo(existing.Id));
        Assert.That(persisted.OrchardName, Is.EqualTo(existing.OrchardName));
    }
#else
    [TestCase(true, MemberOrchardErrors.CodeAlreadyExistsCode)]
    [TestCase(false, "Common.UniqueConstraintViolation")]
    public async Task UnitOfWork_WhenNonZoneUniqueIndexViolated_DoesNotMisclassifyAsZoneCodeAlreadyExists(bool codeWasSupplied, string expectedErrorCode)
    {
        var dupCode = $"VO-{Guid.NewGuid():N}"[..10].ToUpperInvariant();

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.MemberOrchards.Add(MemberOrchard.Create($"Orchard Seed {Guid.NewGuid():N}", "Bến Tre"))
                .Property<string>("OrchardCode").CurrentValue = dupCode;
            await seedDb.SaveChangesAsync();
        }

        using var actScope = _factory.Services.CreateScope();
        var codes = actScope.ServiceProvider.GetRequiredService<IMemberOrchardLegacyCodes>();
        var uow = actScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var ct = TestContext.CurrentContext.CancellationToken;

        await codes.AddAsync(MemberOrchard.Create($"Orchard Dup {Guid.NewGuid():N}", "Orchard Address"),
            dupCode, codeWasSupplied, ct);
        var saveResult = await uow.SaveChangesAsync(ct);

        Assert.Multiple(() =>
        {
            Assert.That(saveResult.IsFailure, Is.True);
            Assert.That(saveResult.Error.Code, Is.EqualTo(expectedErrorCode));
            Assert.That(saveResult.Error.Code, Is.Not.EqualTo(ZoneErrors.ZoneCodeAlreadyExists.Code));
            Assert.That(saveResult.Error.Description, codeWasSupplied ? Does.Contain(dupCode) : Does.Not.Contain(dupCode));
        });
    }
#endif

    [Test]
    public async Task UnitOfWork_WhenGenericUniqueIndexViolated_FallsBackToCommonErrorAndEvaluatesZoneIndexFalse()
    {
        var dupUsername = $"usr_{Guid.NewGuid():N}"[..20];

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.Users.Add(User.Create(dupUsername, $"email1_{Guid.NewGuid():N}@test.com", "hash", "User One"));
            await seedDb.SaveChangesAsync();
        }

        using var actScope = _factory.Services.CreateScope();
        var actDb = actScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = actScope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        actDb.Users.Add(User.Create(dupUsername, $"email2_{Guid.NewGuid():N}@test.com", "hash", "User Two"));
        var saveResult = await uow.SaveChangesAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(saveResult.IsFailure, Is.True);
            Assert.That(saveResult.Error.Code, Is.EqualTo(CommonErrors.UniqueConstraintViolation.Code));
            Assert.That(saveResult.Error.Code, Is.Not.EqualTo(ZoneErrors.ZoneCodeAlreadyExists.Code));
        });
    }

    [Test]
    public async Task UnitOfWork_WhenZoneUniqueIndexViolatedWithoutZoneEntityInEntries_FallsBackToCommonError()
    {
#if NAME_KEY_DROP
        const string existingZoneCode = "SEED  ZONE";
#else
        var existingZoneCode = $"ZN-{Guid.NewGuid():N}"[..15].ToUpperInvariant();
#endif
        Guid orchardId;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchardLegacyCode = $"MO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Seed Orchard", "Bến Tre");
            seedDb.MemberOrchards.Add(orchard);
            seedDb.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            orchardId = orchard.Id;
            seedDb.Zones.Add(Zone.Create(orchardId, "Seed Zone", CreateValidCirclePolygon(106.5, 10.5, 0.001, 10))).SetLegacyCatalogCode("ZoneCode", (existingZoneCode).Trim().ToUpperInvariant());
            await seedDb.SaveChangesAsync();
        }

        var interceptor = new ZoneUniqueIndexMismatchMonitoringInterceptor(orchardId, existingZoneCode);
        using var customFactory = CreateFactoryWithInterceptor(interceptor);
        using var actScope = customFactory.Services.CreateScope();
        var actDb = actScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = actScope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        actDb.Users.Add(User.Create($"usr_{Guid.NewGuid():N}"[..20], $"email_{Guid.NewGuid():N}@test.com", "hash", "User Injected"));
        var saveResult = await uow.SaveChangesAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(saveResult.IsFailure, Is.True);
            Assert.That(saveResult.Error.Code, Is.EqualTo(CommonErrors.UniqueConstraintViolation.Code));
            Assert.That(saveResult.Error.Code, Is.Not.EqualTo(ZoneErrors.ZoneCodeAlreadyExists.Code));
        });
    }

    private sealed class ZoneUniqueIndexMismatchMonitoringInterceptor(Guid orchardId, string existingCode) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            InjectDuplicate(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            InjectDuplicate(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void InjectDuplicate(DbCommand command)
        {
            if (!command.CommandText.Contains("@injected_zone_id", StringComparison.Ordinal) &&
                command.CommandText.Contains("INSERT INTO [Users]", StringComparison.OrdinalIgnoreCase))
            {
                var pId = command.CreateParameter();
                pId.ParameterName = "@injected_zone_id";
                pId.Value = Guid.NewGuid();
                command.Parameters.Add(pId);

                var pOrchardId = command.CreateParameter();
                pOrchardId.ParameterName = "@injected_orchard_id";
                pOrchardId.Value = orchardId;
                command.Parameters.Add(pOrchardId);

                var pCode = command.CreateParameter();
#if NAME_KEY_DROP
                pCode.ParameterName = "@injected_name_key";
                pCode.Value = NormalizedNameKey.Encode(existingCode);
#else
                pCode.ParameterName = "@injected_zone_code";
                pCode.Value = existingCode;
#endif
                command.Parameters.Add(pCode);

                var pName = command.CreateParameter();
                pName.ParameterName = "@injected_zone_name";
#if NAME_KEY_DROP
                pName.Value = existingCode;
#else
                pName.Value = "InjectedDup";
#endif
                command.Parameters.Add(pName);

                var pWkt = command.CreateParameter();
                pWkt.ParameterName = "@injected_zone_wkt";
                pWkt.Value = "POLYGON((106.0 10.0, 106.1 10.0, 106.1 10.1, 106.0 10.1, 106.0 10.0))";
                command.Parameters.Add(pWkt);

#if NAME_KEY_DROP
                const string duplicateInsert = "INSERT INTO [Zones] ([Id], [MemberOrchardId], [NormalizedNameKey], [ZoneName], [ZonePolygon]) VALUES (@injected_zone_id, @injected_orchard_id, @injected_name_key, @injected_zone_name, geometry::STGeomFromText(@injected_zone_wkt, 4326));\r\n";
#elif NAME_KEY_ENFORCE
                var pNameKey = command.CreateParameter();
                pNameKey.ParameterName = "@injected_name_key";
                pNameKey.Value = NormalizedNameKey.Encode("InjectedDup");
                command.Parameters.Add(pNameKey);
                const string duplicateInsert = "INSERT INTO [Zones] ([Id], [MemberOrchardId], [ZoneCode], [ZoneName], [ZonePolygon], [NormalizedNameKey]) VALUES (@injected_zone_id, @injected_orchard_id, @injected_zone_code, @injected_zone_name, geometry::STGeomFromText(@injected_zone_wkt, 4326), @injected_name_key);\r\n";
#else
                const string duplicateInsert = "INSERT INTO [Zones] ([Id], [MemberOrchardId], [ZoneCode], [ZoneName], [ZonePolygon]) VALUES (@injected_zone_id, @injected_orchard_id, @injected_zone_code, @injected_zone_name, geometry::STGeomFromText(@injected_zone_wkt, 4326));\r\n";
#endif
                command.CommandText = duplicateInsert + command.CommandText;
            }
        }
    }

    private static Polygon CreateValidCirclePolygon(double centerLon, double centerLat, double radius, int totalSqlPoints)
    {
        var distinctVertices = totalSqlPoints - 1;
        var coordinates = new Coordinate[totalSqlPoints];
        for (var i = 0; i < distinctVertices; i++)
        {
            var angle = (2.0 * Math.PI * i) / distinctVertices;
            var lon = Math.Round(centerLon + (radius * Math.Cos(angle)), 8);
            var lat = Math.Round(centerLat + (radius * Math.Sin(angle)), 8);
            coordinates[i] = new Coordinate(lon, lat);
        }

        coordinates[distinctVertices] = coordinates[0].Copy();
        return GeometryFactory.CreatePolygon(coordinates);
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CreateFactoryWithInterceptor(IInterceptor interceptor)
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                }

                using var sp = services.BuildServiceProvider();
                var config = sp.GetRequiredService<IConfiguration>();
                var connectionString = config.GetConnectionString("DefaultConnection");

                services.AddDbContext<ApplicationDbContext>(options =>
                    options.UseSqlServer(connectionString, sql => sql.UseNetTopologySuite())
                        .AddInterceptors(interceptor));
            });
        });
    }

    private sealed class RawPolygonProjectionMonitoringInterceptor : DbCommandInterceptor
    {
        public bool ScalarCheckExecuted { get; private set; }
        public bool RawPolygonProjectionExecuted { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            var text = command.CommandText;
            if (text.Contains("STNumPoints", StringComparison.OrdinalIgnoreCase))
            {
                ScalarCheckExecuted = true;
            }
            else if (text.Contains("[ZonePolygon]", StringComparison.OrdinalIgnoreCase))
            {
                RawPolygonProjectionExecuted = true;
            }

            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class RejectingZoneMapPayloadBudgetGuard : IZoneMapPayloadBudgetGuard
    {
        public Result EnsureWithinBudget(ZoneMapListResponse payload, CancellationToken ct = default) =>
            Result.Failure(ZoneErrors.MapReadLimitExceeded);
    }

    private sealed class SerializableReadGateInterceptor : DbCommandInterceptor
    {
        private int _gated;

        public TaskCompletionSource<bool> ScalarCheckCompleted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> ReleaseMaterialization { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ReaderSpid { get; private set; }
        public IsolationLevel? CapturedIsolationLevel { get; private set; }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.Connection is Microsoft.Data.SqlClient.SqlConnection sqlConn)
            {
                ReaderSpid = sqlConn.ServerProcessId;
            }

            if (command.Transaction is not null)
            {
                CapturedIsolationLevel = command.Transaction.IsolationLevel;
            }

            if (command.CommandText.Contains("STNumPoints", StringComparison.OrdinalIgnoreCase)
                && Interlocked.Exchange(ref _gated, 1) == 0)
            {
                ScalarCheckCompleted.TrySetResult(true);
                await ReleaseMaterialization.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class InsertCommandExecutingInterceptor : DbCommandInterceptor
    {
        public TaskCompletionSource<bool> InsertExecuting { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int WriterSpid { get; private set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [Zones]", StringComparison.OrdinalIgnoreCase))
            {
                if (command.Connection is Microsoft.Data.SqlClient.SqlConnection sqlConn)
                {
                    WriterSpid = sqlConn.ServerProcessId;
                }

                InsertExecuting.TrySetResult(true);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [Zones]", StringComparison.OrdinalIgnoreCase))
            {
                if (command.Connection is Microsoft.Data.SqlClient.SqlConnection sqlConn)
                {
                    WriterSpid = sqlConn.ServerProcessId;
                }

                InsertExecuting.TrySetResult(true);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class CompetingZoneInsertBeforeSaveInterceptor(
        IServiceProvider rootServices,
        Guid orchardId,
        string competitor,
        Polygon competingPolygon) : SaveChangesInterceptor
    {
        private int _triggered;

        public bool Triggered => _triggered == 1;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is ApplicationDbContext db
                && db.ChangeTracker.Entries<Zone>().Any(e => e.State == EntityState.Added && e.Entity.MemberOrchardId == orchardId
#if NAME_KEY_DROP
                    && NormalizedNameKey.Encode(e.Entity.ZoneName).SequenceEqual(NormalizedNameKey.Encode(competitor)))
#else
                    && e.Property<string>("ZoneCode").CurrentValue == competitor)
#endif
                && Interlocked.Exchange(ref _triggered, 1) == 0)
            {
                using var competingScope = rootServices.CreateScope();
                var competingDb = competingScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
                competingDb.Zones.Add(Zone.Create(orchardId, competitor, competingPolygon));
#else
                competingDb.Zones.Add(Zone.Create(orchardId, "Competing Winner Zone", competingPolygon)).SetLegacyCatalogCode("ZoneCode", competitor.Trim().ToUpperInvariant());
#endif
                await competingDb.SaveChangesAsync(cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
