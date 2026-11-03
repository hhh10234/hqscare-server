using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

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
        var orchard = MemberOrchard.Create(
            $"VO_{suffix}",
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
        var dto = await response.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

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
        var dto = await response.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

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
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);
        var initialToken = initialDto!.RowVersion;

        var polygonDto = CreateGeoJsonPolygon(105.70, 10.00, 105.80, 10.10);
        var request = new ConfigureBoundaryRequest(polygonDto, initialToken);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);
        var resultDto = await response.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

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
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", CreateNtsPolygon(105.72, 10.02, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
        }

        var initialGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

        var largerPolygon = CreateGeoJsonPolygon(105.69, 9.99, 105.81, 10.11);
        var request = new ConfigureBoundaryRequest(largerPolygon, initialDto!.RowVersion);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/boundary", request);
        var resultDto = await response.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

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
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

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
            var zone = Zone.Create(orchard.Id, "ZN-EAST", "Khu Phía Đông", CreateNtsPolygon(105.76, 10.06, 105.79, 10.09));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
        }

        var initialGet = await client.GetAsync($"/api/orchards/{orchard.Id}/boundary");
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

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
        var initialDto = await initialGet.Content.ReadFromJsonAsync<BoundaryDto>(JsonOptions);

        var selfIntersecting = new GeoJsonPolygonDto(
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
        var request = new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.80, 10.10), staleToken);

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
        var request = new CreateZoneRequest("ZN-A", "Khu Vực A", zonePolygon);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var zoneDto = await response.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            Assert.That(zoneDto.ZoneCode, Is.EqualTo("ZN-A"));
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
        var request = new CreateZoneRequest("ZN-B", "Khu Vực B", zonePolygon);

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
        var request = new CreateZoneRequest("ZN-OUT", "Khu Ngoài Vườn", outsidePolygon);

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
    public async Task CreateZone_WhenDuplicateZoneCodeInSameOrchard_Returns409ZoneCodeAlreadyExists()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
        }

        var request = new CreateZoneRequest("zn-01", "Khu Trùng Mã", CreateGeoJsonPolygon(105.74, 10.01, 105.76, 10.03));

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(ZoneErrors.ZoneCodeAlreadyExists.Code));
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
            var zone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
        }

        var overlappingPolygon = CreateGeoJsonPolygon(105.73, 10.02, 105.76, 10.05);
        var request = new CreateZoneRequest("ZN-02", "Khu Đè Lấn", overlappingPolygon);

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
            var zone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
        }

        var touchingPolygon = CreateGeoJsonPolygon(105.74, 10.01, 105.77, 10.04);
        var request = new CreateZoneRequest("ZN-TOUCH", "Khu Chạm Biên", touchingPolygon);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones", request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task GetZones_WhenZonesExist_Returns200WithPaginatedListOrderedByZoneCodeThenId()
    {
        // Arrange
        var (client, orchard, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone3 = Zone.Create(orchard.Id, "ZN-03", "Khu 3", CreateNtsPolygon(105.71, 10.01, 105.72, 10.02));
            var zone1 = Zone.Create(orchard.Id, "ZN-01", "Khu 1", CreateNtsPolygon(105.73, 10.01, 105.74, 10.02));
            var zone2 = Zone.Create(orchard.Id, "ZN-02", "Khu 2", CreateNtsPolygon(105.75, 10.01, 105.76, 10.02));
            await db.Zones.AddRangeAsync(zone3, zone1, zone2);
            await db.SaveChangesAsync();
        }

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones?pageNumber=1&pageSize=10");
        var pagedResult = await response.Content.ReadFromJsonAsync<PaginatedList<ZoneDto>>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(pagedResult, Is.Not.Null);
            Assert.That(pagedResult!.Items.Count, Is.EqualTo(3));
            Assert.That(pagedResult.Items[0].ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(pagedResult.Items[1].ZoneCode, Is.EqualTo("ZN-02"));
            Assert.That(pagedResult.Items[2].ZoneCode, Is.EqualTo("ZN-03"));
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
            var zone = Zone.Create(orchard.Id, "ZN-DETAIL", "Khu Chi Tiết", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await response.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(zoneDto, Is.Not.Null);
            Assert.That(zoneDto!.Id, Is.EqualTo(zoneId));
            Assert.That(zoneDto.ZoneCode, Is.EqualTo("ZN-DETAIL"));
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
            var zone = Zone.Create(orchard.Id, "ZN-01", "Khu Cũ", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var initialZoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);

        var updatedPolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.75, 10.05);
        var request = new UpdateZoneRequest("Khu Đã Sửa Tên", updatedPolygon, initialZoneDto!.RowVersion);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}", request);
        var updatedDto = await response.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);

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
            var zone1 = Zone.Create(orchard.Id, "ZN-01", "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03));
            var zone2 = Zone.Create(orchard.Id, "ZN-02", "Khu 2", CreateNtsPolygon(105.75, 10.01, 105.77, 10.03));
            await db.Zones.AddRangeAsync(zone1, zone2);
            await db.SaveChangesAsync();
            zone1Id = zone1.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone1Id}");
        var initialZone1Dto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);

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
            var zone = Zone.Create(orchard.Id, "ZN-SELF", "Khu Tự Giao", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var initialDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);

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
            var zone = Zone.Create(orchard.Id, "ZN-ROW-GUARD", "Khu Có Luống Cây", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            // Seed planting row inside eastern portion of the zone (105.73)
            var row = PlantingRow.Create(zoneId, "ROW-GUARD-01", "Hàng Cam 1", CreateNtsLineString(105.73, 10.02, 105.73, 10.03));
            db.PlantingRows.Add(row);
            await db.SaveChangesAsync();
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);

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
            var zone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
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
            var zone = Zone.Create(orchard.Id, "ZN-DEL-STALE", "Khu Xoá Stale", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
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
            var zone = Zone.Create(orchard.Id, "ZN-DEL", "Khu Sắp Xoá", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-ROW", "Khu Có Luống", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
            zoneId = zone.Id;

            var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng Cam 1", CreateNtsLineString(105.71, 10.01, 105.72, 10.02));
            db.PlantingRows.Add(row);
            await db.SaveChangesAsync();
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-HIST", "Khu Có Lịch Sử", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-EXP", "Khu Có Chi Phí", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-FIND", "Khu Có Ghi Nhận", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-INSP", "Khu Có Giám Sát", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);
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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-CROP", "Khu Có Mùa Vụ", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);

            var fruitType = FruitType.Create($"FT-{Guid.NewGuid():N}"[..10], $"Fruit {Guid.NewGuid():N}");
            db.FruitTypes.Add(fruitType);
            var variety = Variety.Create(fruitType.Id, $"VR-{Guid.NewGuid():N}"[..10], "Da Xanh");
            db.Varieties.Add(variety);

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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-TASK", "Khu Có Công Việc", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            var otherZone = Zone.Create(orchard.Id, "ZN-OTHER", "Khu Tham Chiếu", CreateNtsPolygon(105.75, 10.01, 105.78, 10.04));
            db.Zones.Add(zone);
            db.Zones.Add(otherZone);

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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-REV", "Khu Có Giao Dịch", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);

            var fruitType = FruitType.Create($"FT-{Guid.NewGuid():N}"[..10], $"Fruit {Guid.NewGuid():N}");
            db.FruitTypes.Add(fruitType);
            var variety = Variety.Create(fruitType.Id, $"VR-{Guid.NewGuid():N}"[..10], "Cát Chu");
            db.Varieties.Add(variety);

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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-HARV", "Khu Có Thu Hoạch", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);

            var fruitType = FruitType.Create($"FT-{Guid.NewGuid():N}"[..10], $"Fruit {Guid.NewGuid():N}");
            db.FruitTypes.Add(fruitType);
            var variety = Variety.Create(fruitType.Id, $"VR-{Guid.NewGuid():N}"[..10], "An Phước");
            db.Varieties.Add(variety);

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
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
            var zone = Zone.Create(orchard.Id, "ZN-LOT", "Khu Có Lô Giao", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04));
            db.Zones.Add(zone);

            var fruitType = FruitType.Create($"FT-{Guid.NewGuid():N}"[..10], $"Fruit {Guid.NewGuid():N}");
            db.FruitTypes.Add(fruitType);
            var variety = Variety.Create(fruitType.Id, $"VR-{Guid.NewGuid():N}"[..10], "Xuồng");
            db.Varieties.Add(variety);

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
                allocation).Value;
            db.DeliveryLots.Add(deliveryLot);

            await db.SaveChangesAsync();
            zoneId = zone.Id;
            deliveryLotId = deliveryLot.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zoneId}");
        var zoneDto = await getResponse.Content.ReadFromJsonAsync<ZoneDto>(JsonOptions);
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
}
