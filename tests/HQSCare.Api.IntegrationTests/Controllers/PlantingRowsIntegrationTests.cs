using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Services;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class PlantingRowsIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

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

    private static Point CreateNtsPoint(double x, double y) =>
        GeometryFactory.CreatePoint(new Coordinate(x, y));

    private static GeoJsonLineString CreateGeoJsonLineString(double x1, double y1, double x2, double y2) =>
        new("LineString", [[x1, y1], [x2, y2]]);

    private static GeoJsonPolygon CreateGeoJsonPolygon(double minX, double minY, double maxX, double maxY) =>
        new("Polygon",
        [
            [
                [minX, minY],
                [maxX, minY],
                [maxX, maxY],
                [minX, maxY],
                [minX, minY]
            ]
        ]);

    private async Task<(HttpClient Client, MemberOrchard Orchard, Zone Zone, Guid OwnerId)> SetupOwnerOrchardAndZoneAsync()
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
            approximateArea: 5000m,
            contactInformation: "0901234567",
            ownerId: ownerId);

        // Orchard boundary: [105.70, 10.00] to [105.80, 10.10]
        orchard.UpdateBoundary(CreateNtsPolygon(105.70, 10.00, 105.80, 10.10));
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);

        // Zone: [105.71, 10.01] to [105.75, 10.05]
        var zoneLegacyCode = ($"ZN_{suffix}").Trim().ToUpperInvariant();
        var zone = Zone.Create(orchard.Id, $"Khu {suffix}", CreateNtsPolygon(105.71, 10.01, 105.75, 10.05));
        db.Zones.Add(zone);
        db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);

        await db.SaveChangesAsync();

        return (client, orchard, zone, ownerId);
    }

    [Test]
    public async Task GetRows_WhenRowsExist_Returns200WithPaginatedListOrderedByNameThenId()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var r3LegacyCode = "ROW-01";
            var r3 = PlantingRow.Create(zone.Id, "Hàng 3", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            var r1LegacyCode = "ROW-03";
            var r1 = PlantingRow.Create(zone.Id, "Hàng 1", CreateNtsLineString(105.72, 10.03, 105.74, 10.03));
            var r2LegacyCode = "ROW-02";
            var r2 = PlantingRow.Create(zone.Id, "Hàng 2", CreateNtsLineString(105.72, 10.04, 105.74, 10.04));
            await db.PlantingRows.AddRangeAsync(r3, r1, r2);
            db.Entry(r1).SetLegacyCatalogCode("RowCode", r1LegacyCode);
            db.Entry(r2).SetLegacyCatalogCode("RowCode", r2LegacyCode);
            db.Entry(r3).SetLegacyCatalogCode("RowCode", r3LegacyCode);
            await db.SaveChangesAsync();
        }

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows?pageNumber=1&pageSize=10");
        var pagedList = await response.Content.ReadFromJsonAsync<PaginatedList<PlantingRowResponse>>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(pagedList, Is.Not.Null);
            Assert.That(pagedList!.Items, Has.Count.EqualTo(3));
            Assert.That(pagedList.Items[0].RowName, Is.EqualTo("Hàng 1"));
            Assert.That(pagedList.Items[1].RowName, Is.EqualTo("Hàng 2"));
            Assert.That(pagedList.Items[2].RowName, Is.EqualTo("Hàng 3"));
            Assert.That(pagedList.Items[0].RowVersion, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public async Task GetRowById_WhenExists_Returns200WithPlantingRowDto()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-DET";
            var row = PlantingRow.Create(zone.Id, "Hàng Chi Tiết", CreateNtsLineString(105.72, 10.02, 105.74, 10.04));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(payload.RootElement.TryGetProperty("rowCode", out _), Is.False);
        var dto = payload.RootElement.Deserialize<PlantingRowResponse>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Id, Is.EqualTo(rowId));
            Assert.That(dto.RowName, Is.EqualTo("Hàng Chi Tiết"));
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(dto.RowLineGeometry, Is.Not.Null);
            Assert.That(dto.RowLineGeometry.Type, Is.EqualTo("LineString"));
        });
    }

    [Test]
    public async Task GetRowById_WhenNotExists_Returns404NotFound()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        var nonExistentId = Guid.NewGuid();

        // Act
        var response = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{nonExistentId}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(PlantingRowErrors.NotFound(nonExistentId).Code));
        });
    }

    [Test]
    public async Task CreateRow_WhenValid_Returns201CreatedAndPersistsRowAndAudit()
    {
        // Arrange
        var (client, orchard, zone, ownerId) = await SetupOwnerOrchardAndZoneAsync();

        var lineDto = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.04);
        var request = new CreatePlantingRowRequest("Hàng Mới Tạo", lineDto);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows", request);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(payload.RootElement.TryGetProperty("rowCode", out _), Is.False);
        var resultDto = payload.RootElement.Deserialize<PlantingRowResponse>(JsonOptions);
        var location = response.Headers.Location?.ToString();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedRow = resultDto != null ? await db.PlantingRows.FirstOrDefaultAsync(r => r.Id == resultDto.Id) : null;
        var audit = resultDto != null ? await db.ChangeHistories.FirstOrDefaultAsync(h => h.EntityType == "PlantingRow" && h.EntityId == resultDto.Id) : null;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(resultDto, Is.Not.Null);
            Assert.That(resultDto!.RowName, Is.EqualTo("Hàng Mới Tạo"));
            Assert.That(resultDto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(location, Is.EqualTo($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{resultDto.Id}"));
            Assert.That(savedRow, Is.Not.Null);
            Assert.That(audit, Is.Not.Null);
#if NAME_KEY_DROP
            db.Entry(savedRow!).AssertV1NameKey(request.RowName);
            using var snapshot = JsonDocument.Parse(audit!.NewValues!);
            Assert.That(snapshot.RootElement.GetProperty("RowName").GetString(), Is.EqualTo(request.RowName));
            Assert.That(snapshot.RootElement.TryGetProperty("RowCode", out _), Is.False);
#else
            var code = db.Entry(savedRow!).Property<string>("RowCode").CurrentValue;
            Assert.That(code, Does.Match("^ROW_[0-9A-F]{32}$"));
            Assert.That(audit!.NewValues, Does.Contain(code));
#endif
            Assert.That(audit!.Action, Is.EqualTo("Create"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task CreateRow_WhenLineOutsideZonePolygon_Returns400NotWithinZonePolygon()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();

        // Zone is [105.71, 10.01] to [105.75, 10.05]. Line is outside at 105.76 to 105.78
        var outsideLine = CreateGeoJsonLineString(105.76, 10.02, 105.78, 10.04);
        var request = new CreatePlantingRowRequest("Hàng Ngoài Khu", outsideLine);

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon.Code));
        });
    }

    [Test]
    public async Task CreateRow_WhenObsoleteCodeMatchesExistingRow_AllocatesItsOwnCode()
    {
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        const string existingCode = "ROW-DUP";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existingRow = PlantingRow.Create(zone.Id, "Existing row", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
        db.PlantingRows.Add(existingRow);
        db.Entry(existingRow).SetLegacyCatalogCode("RowCode", existingCode);
        await db.SaveChangesAsync();

        using var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows", new
        {
            RowCode = existingCode,
            RowName = "New row",
            RowLineGeometry = CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03)
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = body.RootElement.GetProperty("id").GetGuid();
        var stored = await db.PlantingRows.FindAsync(id);
        Assert.That(stored, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(id, Is.Not.EqualTo(existingRow.Id));
            Assert.That(body.RootElement.GetProperty("rowName").GetString(), Is.EqualTo("New row"));
            Assert.That(body.RootElement.TryGetProperty("rowCode", out _), Is.False);
#if NAME_KEY_DROP
            db.Entry(stored!).AssertV1NameKey("New row");
#else
            Assert.That(db.Entry(stored!).Property<string>("RowCode").CurrentValue, Does.Match("^ROW_[0-9A-F]{32}$"));
#endif
        });
    }

    [Test]
    public async Task CreateRow_WhenSameRowCodeInDifferentZone_Returns201Created()
    {
        // Arrange
        var (client, orchard, zone1, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid zone2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var existingRowLegacyCode = "ROW-SHARED";
            var existingRow = PlantingRow.Create(zone1.Id, "Hàng Ở Khu 1", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(existingRow);
            db.Entry(existingRow).SetLegacyCatalogCode("RowCode", existingRowLegacyCode);

            // Zone 2 within orchard boundary: [105.76, 10.01] to [105.79, 10.05]
            var zone2LegacyCode = "ZN-02-SHARED";
            var zone2 = Zone.Create(orchard.Id, "Khu 2", CreateNtsPolygon(105.76, 10.01, 105.79, 10.05));
            db.Zones.Add(zone2);
            db.Entry(zone2).SetLegacyCatalogCode("ZoneCode", zone2LegacyCode);
            await db.SaveChangesAsync();
            zone2Id = zone2.Id;
        }

        var request = new CreatePlantingRowRequest("Hàng Ở Khu 2", CreateGeoJsonLineString(105.77, 10.02, 105.78, 10.04));

        // Act
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone2Id}/rows", request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task UpdateRow_WhenValidAndNoFarPositions_Returns200WithNewRowVersionAndAudit()
    {
        // Arrange
        var (client, orchard, zone, ownerId) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-UPD";
            var row = PlantingRow.Create(zone.Id, "Hàng Ban Đầu", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var initialDto = await getResponse.Content.ReadFromJsonAsync<PlantingRowResponse>(JsonOptions);

        var updatedLine = CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03);
        var request = new UpdatePlantingRowRequest("Hàng Đã Đổi Tên", updatedLine, initialDto!.RowVersion);

        // Act 1: First update
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", request);
        var updatedDto = await response.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(JsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowInDb = await verifyDb.PlantingRows.FirstAsync(r => r.Id == rowId);
        var audit = await verifyDb.ChangeHistories.FirstOrDefaultAsync(h => h.EntityType == "PlantingRow" && h.EntityId == rowId && h.Action == "Update");

        // Assert 1: Properties, post-commit SQL rowversion equality
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updatedDto, Is.Not.Null);
            Assert.That(updatedDto!.RowName, Is.EqualTo("Hàng Đã Đổi Tên"));
            Assert.That(updatedDto.HasFarPositions, Is.False);
            Assert.That(updatedDto.FarPositions, Is.Empty);
            Assert.That(updatedDto.RowVersion, Is.Not.Null.And.Not.EqualTo(initialDto.RowVersion));
            Assert.That(updatedDto.RowVersion, Is.EqualTo(Convert.ToBase64String(rowInDb.RowVersion)), "Response RowVersion must equal committed SQL rowversion.");
            Assert.That(rowInDb.RowName, Is.EqualTo("Hàng Đã Đổi Tên"));
            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.ChangedBy, Is.EqualTo(ownerId));
        });

        // Act 2: Consecutive update using the new post-commit RowVersion (proving post-commit token reuse)
        var secondRequest = new UpdatePlantingRowRequest("Hàng Đổi Lần 2", updatedLine, updatedDto!.RowVersion);
        var secondResponse = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", secondRequest);
        var secondUpdatedDto = await secondResponse.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(JsonOptions);

        // Assert 2
        Assert.Multiple(() =>
        {
            Assert.That(secondResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(secondUpdatedDto, Is.Not.Null);
            Assert.That(secondUpdatedDto!.RowName, Is.EqualTo("Hàng Đổi Lần 2"));
            Assert.That(secondUpdatedDto.RowVersion, Is.Not.Null.And.Not.EqualTo(updatedDto.RowVersion));
        });
    }

    [Test]
    public async Task UpdateRow_WhenLineOutsideZonePolygon_Returns400NotWithinZonePolygon()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-01";
            var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var initialDto = await getResponse.Content.ReadFromJsonAsync<PlantingRowResponse>(JsonOptions);

        var outsideLine = CreateGeoJsonLineString(105.76, 10.02, 105.78, 10.04);
        var request = new UpdatePlantingRowRequest("Hàng Ngoài Vùng", outsideLine, initialDto!.RowVersion);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", request);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon.Code));
        });
    }

    [Test]
    public async Task UpdateRow_WhenStaleRowVersion_Returns409ConcurrencyConflict()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-STALE";
            var row = PlantingRow.Create(zone.Id, "Hàng Stale", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        var staleToken = Convert.ToBase64String(new byte[8]);
        var request = new UpdatePlantingRowRequest("Hàng Mới", CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.03), staleToken);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", request);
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
    public async Task UpdateRow_WhenPositionsExist_CorrectlyClassifiesFarPositionsStrict2Meters()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;
        Guid nearPosId;
        Guid farPosId;
        Coordinate initialNearCoord;
        Coordinate initialFarCoord;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Baseline line along lat 10.020000: from lon 105.720000 to lon 105.730000
            var rowLegacyCode = "ROW-POS";
            var row = PlantingRow.Create(zone.Id, "Hàng Có Cây", CreateNtsLineString(105.720000, 10.020000, 105.730000, 10.020000));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;

            // Position 1 (Near): point at (105.725000, 10.020010) -> delta lat 0.000010 deg ≈ 1.11m <= 2.0m
            var nearPoint = GeometryFactory.CreatePoint(new Coordinate(105.725000, 10.020010));
            var nearPos = PlantPosition.Create(rowId, 1, nearPoint);

            // Position 2 (Far): point at (105.725000, 10.020060) -> delta lat 0.000060 deg ≈ 6.65m > 2.0m
            var farPoint = GeometryFactory.CreatePoint(new Coordinate(105.725000, 10.020060));
            var farPos = PlantPosition.Create(rowId, 2, farPoint);

            await db.PlantPositions.AddRangeAsync(nearPos, farPos);
            await db.SaveChangesAsync();
            nearPosId = nearPos.Id;
            farPosId = farPos.Id;
            initialNearCoord = nearPoint.Coordinate;
            initialFarCoord = farPoint.Coordinate;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var initialDto = await getResponse.Content.ReadFromJsonAsync<PlantingRowResponse>(JsonOptions);

        // Update line to stay along lat 10.020000
        var lineDto = CreateGeoJsonLineString(105.720000, 10.020000, 105.730000, 10.020000);
        var request = new UpdatePlantingRowRequest("Hàng Có Cây Cập Nhật", lineDto, initialDto!.RowVersion);

        // Act
        var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", request);
        var updatedDto = await response.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(JsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var positionsInDb = await verifyDb.PlantPositions.Where(p => p.PlantingRowId == rowId).ToListAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updatedDto, Is.Not.Null);
            Assert.That(updatedDto!.HasFarPositions, Is.True);
            Assert.That(updatedDto.FarPositions, Has.Count.EqualTo(1));
            Assert.That(updatedDto.FarPositions[0].PositionId, Is.EqualTo(farPosId));
            Assert.That(updatedDto.FarPositions[0].PositionCode, Is.EqualTo(2));
            Assert.That(updatedDto.FarPositions[0].DistanceMeters, Is.GreaterThan(2.0));

            // AC-05: Both positions preserve ID, coordinates and row membership 100% exactly without mutation
            Assert.That(positionsInDb, Has.Count.EqualTo(2));

            var pNear = positionsInDb.First(p => p.Id == nearPosId);
            Assert.That(pNear.PlantingRowId, Is.EqualTo(rowId));
            Assert.That(pNear.PositionCode, Is.EqualTo(1));
            Assert.That(pNear.Coordinates.X, Is.EqualTo(initialNearCoord.X));
            Assert.That(pNear.Coordinates.Y, Is.EqualTo(initialNearCoord.Y));

            var pFar = positionsInDb.First(p => p.Id == farPosId);
            Assert.That(pFar.PlantingRowId, Is.EqualTo(rowId));
            Assert.That(pFar.PositionCode, Is.EqualTo(2));
            Assert.That(pFar.Coordinates.X, Is.EqualTo(initialFarCoord.X));
            Assert.That(pFar.Coordinates.Y, Is.EqualTo(initialFarCoord.Y));
        });
    }

    [Test]
    public async Task DeleteRow_WhenValidAndEmpty_Returns200AndRecordsDeleteAudit()
    {
        // Arrange
        var (client, orchard, zone, ownerId) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-DEL";
            var row = PlantingRow.Create(zone.Id, "Hàng Sắp Xóa", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);

            // Audit record for Create (per ADR-021: existing ChangeHistory does not block deletion)
            var createAudit = ChangeHistory.Create(
                entityType: "PlantingRow",
                entityId: row.Id,
                action: "Create",
                changedFields: "RowCode,RowName",
                oldValues: null,
                newValues: "{}",
                reason: "Audit tạo ban đầu",
                changedBy: ownerId,
                actorType: ActorType.User,
                changedAt: DateTimeOffset.UtcNow);
            db.ChangeHistories.Add(createAudit);

            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var rowDto = await getResponse.Content.ReadFromJsonAsync<PlantingRowResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(rowDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion={encodedToken}");
        var content = await response.Content.ReadAsStringAsync();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.PlantingRows.AnyAsync(r => r.Id == rowId);
        var audits = await verifyDb.ChangeHistories.Where(h => h.EntityType == "PlantingRow" && h.EntityId == rowId).ToListAsync();
        var deleteAudit = audits.FirstOrDefault(h => h.Action == "Delete");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(string.IsNullOrWhiteSpace(content), Is.True, "DELETE must return empty body.");
            Assert.That(exists, Is.False, "Deleted row must be removed from DB.");
            Assert.That(audits.Any(h => h.Action == "Create"), Is.True, "Create audit must be preserved.");
            Assert.That(deleteAudit, Is.Not.Null, "Delete audit must be appended.");
            Assert.That(deleteAudit!.ChangedBy, Is.EqualTo(ownerId));
#if NAME_KEY_DROP
            Assert.That(deleteAudit.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
            using var snapshot = JsonDocument.Parse(deleteAudit.OldValues!);
            Assert.That(snapshot.RootElement.GetProperty("RowName").GetString(), Is.EqualTo("Hàng Sắp Xóa"));
            Assert.That(snapshot.RootElement.TryGetProperty("RowCode", out _), Is.False);
#else
            Assert.That(deleteAudit.ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
            Assert.That(deleteAudit.OldValues, Does.Contain("ROW-DEL"));
#endif
            Assert.That(deleteAudit.NewValues, Is.Null);
        });
    }

    [Test]
    public async Task DeleteRow_WhenStaleRowVersion_Returns409ConcurrencyConflict()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-DEL-STALE";
            var row = PlantingRow.Create(zone.Id, "Hàng Stale", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        var staleToken = Uri.EscapeDataString(Convert.ToBase64String(new byte[8]));

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion={staleToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.PlantingRows.AnyAsync(r => r.Id == rowId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(exists, Is.True, "Row must not be deleted on concurrency conflict.");
        });
    }

    [Test]
    public async Task DeleteRow_WhenMissingOrInvalidRowVersion_Returns400BadRequest()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-DEL-FMT";
            var row = PlantingRow.Create(zone.Id, "Hàng Format Test", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        // Act 1a: missing query parameter completely (no ?rowVersion= query string)
        var resNoQuery = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");

        // Act 1b: empty query parameter value (?rowVersion=)
        var resEmptyQuery = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion=");

        // Act 2: malformed base64
        var resMalformed = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion=not-base64");

        // Act 3: valid base64 but wrong length (4 bytes instead of 8 bytes)
        var resWrongLength = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion=AAAAAA==");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(resNoQuery.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(resEmptyQuery.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(resMalformed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(resWrongLength.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        });
    }

    [Test]
    public async Task DeleteRow_WhenHasPositions_Returns409CannotDeleteWithPositions()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-HAS-POS";
            var row = PlantingRow.Create(zone.Id, "Hàng Có Vị Trí", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;

            var pos = PlantPosition.Create(rowId, 1, GeometryFactory.CreatePoint(new Coordinate(105.725, 10.02)));
            db.PlantPositions.Add(pos);
            await db.SaveChangesAsync();
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var rowDto = await getResponse.Content.ReadFromJsonAsync<PlantingRowResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(rowDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion={encodedToken}");
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.PlantingRows.AnyAsync(r => r.Id == rowId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(PlantingRowErrors.CannotDeleteWithPositions.Code));
            Assert.That(exists, Is.True, "Row with plant positions must not be deleted.");
        });
    }

    [Test]
    public async Task DeleteRow_WhenHasOperationalHistory_SoftDeletesAndPreservesRowInDatabase()
    {
        // Arrange
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-HAS-HIST";
            var row = PlantingRow.Create(zone.Id, "Hàng Có Lịch Sử", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;

            var inspectionResult = InspectionResult.Create(
                orchard.Id,
                new DateOnly(2026, 10, 30),
                InspectionScope.Row,
                InspectionOutcome.NoAbnormality,
                new DateOnly(2026, 10, 30),
                targetRowId: rowId,
                targetRow: row,
                targetRowZone: zone);
            Assert.That(inspectionResult.IsSuccess, Is.True, inspectionResult.Error.Description);

            db.InspectionResults.Add(inspectionResult.Value);
            await db.SaveChangesAsync();
        }

        var getResponse = await client.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var rowDto = await getResponse.Content.ReadFromJsonAsync<PlantingRowResponse>(JsonOptions);
        var encodedToken = Uri.EscapeDataString(rowDto!.RowVersion);

        // Act
        var response = await client.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion={encodedToken}");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existsActive = await verifyDb.PlantingRows.AnyAsync(r => r.Id == rowId);
        var archivedRow = await verifyDb.PlantingRows
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == rowId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(existsActive, Is.False, "Soft-deleted row must be filtered out of active queries.");
            Assert.That(archivedRow, Is.Not.Null, "Row with operational history must be preserved via soft-delete.");
            Assert.That(archivedRow!.IsDeleted, Is.True);
            Assert.That(archivedRow.RowName, Does.EndWith($"~del~{rowId:N}"));
        });
    }

    [Test]
    public async Task Endpoints_WhenWrongOwner_Returns404NotFound()
    {
        // Arrange: Owner 1 owns Orchard 1
        var (_, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-OWNER";
            var row = PlantingRow.Create(zone.Id, "Hàng Chủ Sở Hữu", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        // Create and login as Owner 2 (different user)
        var (token2, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client2 = _factory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);

        var line = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);
        var createReq = new CreatePlantingRowRequest("Hàng", line);
        var updateReq = new UpdatePlantingRowRequest("Hàng Đổi", line, Convert.ToBase64String(new byte[8]));

        // Act: Owner 2 tries all 5 endpoints on Owner 1's orchard
        var resGetList = await client2.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows");
        var resGetById = await client2.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var resPost = await client2.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows", createReq);
        var resPut = await client2.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", updateReq);
        var resDelete = await client2.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion={Convert.ToBase64String(new byte[8])}");

        // Assert: 404 Not Found on all 5 (to protect resource existence per ADR-014)
        Assert.Multiple(() =>
        {
            Assert.That(resGetList.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(resGetById.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(resPost.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(resPut.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(resDelete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task Endpoints_WhenNonOwnerRole_Returns403Forbidden()
    {
        // Arrange
        var (_, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-AUTH";
            var row = PlantingRow.Create(zone.Id, "Hàng Auth", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
        }

        // Login as CooperativeRepresentative (non-owner role)
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var workerClient = _factory.CreateClient();
        workerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var line = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);
        var createReq = new CreatePlantingRowRequest("Hàng", line);
        var updateReq = new UpdatePlantingRowRequest("Hàng Đổi", line, Convert.ToBase64String(new byte[8]));

        // Act: Non-owner calls all 5 endpoints
        var resGetList = await workerClient.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows");
        var resGetById = await workerClient.GetAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}");
        var resPost = await workerClient.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows", createReq);
        var resPut = await workerClient.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", updateReq);
        var resDelete = await workerClient.DeleteAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}?rowVersion={Convert.ToBase64String(new byte[8])}");

        // Assert: 403 Forbidden on all 5
        Assert.Multiple(() =>
        {
            Assert.That(resGetList.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(resGetById.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(resPost.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(resPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(resDelete.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
    }

    [Test]
    public async Task UpdateRow_WhenDistanceCalculationFails_RollsBackTransactionAndPreservesOriginalRowAndZeroAudit()
    {
        // Arrange
        var (client, orchard, zone, ownerId) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;
        string initialRowVersion;
        const string initialRowName = "Hàng Ban Đầu";
        var initialLine = CreateNtsLineString(105.72, 10.02, 105.74, 10.02);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-CALC-FAIL";
            var row = PlantingRow.Create(zone.Id, initialRowName, initialLine);
            var pos = PlantPosition.Create(row.Id, 1, CreateNtsPoint(105.73, 10.02));
            row.AddPosition(pos);
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
            initialRowVersion = RowVersionHelper.ToBase64(row.RowVersion);
        }

        try
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = (line, pos, b, internalCts, ext) =>
            {
                return Result.Failure<IReadOnlyList<PlantPositionDistanceResult>>(PlantingRowErrors.DistanceCalculationFailed);
            };

            var updateLine = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.03);
            var request = new UpdatePlantingRowRequest("Hàng Đổi Tên", updateLine, initialRowVersion);

            // Act
            var response = await client.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", request);

            // Assert: 500 Internal Server Error ProblemDetails
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

            // Assert: Snapshot in SQL Server proves zero mutation and zero audit
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowInDb = await verifyDb.PlantingRows.AsNoTracking().FirstAsync(r => r.Id == rowId);
            var audits = await verifyDb.ChangeHistories.AsNoTracking()
                .Where(h => h.EntityType == "PlantingRow" && h.EntityId == rowId && h.Action == "Update")
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(rowInDb.RowName, Is.EqualTo(initialRowName), "Row name must remain unchanged after rollback.");
                Assert.That(RowVersionHelper.ToBase64(rowInDb.RowVersion), Is.EqualTo(initialRowVersion), "RowVersion must remain unchanged after rollback.");
                Assert.That(rowInDb.RowLineGeometry.Coordinates[0].X, Is.EqualTo(initialLine.Coordinates[0].X));
                Assert.That(rowInDb.RowLineGeometry.Coordinates[0].Y, Is.EqualTo(initialLine.Coordinates[0].Y));
                Assert.That(rowInDb.RowLineGeometry.Coordinates[1].X, Is.EqualTo(initialLine.Coordinates[1].X));
                Assert.That(rowInDb.RowLineGeometry.Coordinates[1].Y, Is.EqualTo(initialLine.Coordinates[1].Y));
                Assert.That(audits, Is.Empty, "Zero audit records must be persisted when transaction rolls back on calculation failure.");
            });
        }
        finally
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = null;
        }
    }

    [Test]
    public async Task UpdateRow_WhenExternalCancellationRequested_RollsBackTransactionAndPreservesOriginalRowAndZeroAudit()
    {
        // Arrange
        var (client, orchard, zone, ownerId) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;
        string initialRowVersion;
        const string initialRowName = "Hàng Trước Hủy";
        var initialLine = CreateNtsLineString(105.72, 10.02, 105.74, 10.02);
        var initialPosCoords = CreateNtsPoint(105.73, 10.02);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-OCE-ROLLBACK";
            var row = PlantingRow.Create(zone.Id, initialRowName, initialLine);
            var pos = PlantPosition.Create(row.Id, 1, initialPosCoords);
            row.AddPosition(pos);
            db.PlantingRows.Add(row);
            db.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await db.SaveChangesAsync();
            rowId = row.Id;
            initialRowVersion = RowVersionHelper.ToBase64(row.RowVersion);
        }

        var seamEnteredSem = new SemaphoreSlim(0, 1);
        var extTokenCanceledAtSeamSem = new SemaphoreSlim(0, 1);
        var serverRollbackCompletedSem = new SemaphoreSlim(0, 1);
        var serverRequestCompletedSem = new SemaphoreSlim(0, 1);
        var extCancelledObserved = false;
        Exception? serverRollbackException = null;
        var serverRollbackSucceeded = false;
        var serverRollbackCompleted = false;
        var serverRequestCompleted = false;
        var serverRequestCompletedState = 0;

        // Test-only instrumentation: observe server rollback completion deterministically via ISpatialTransactionManager
        var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new ServerRequestCompletionStartupFilter(() =>
                {
                    if (Interlocked.Exchange(ref serverRequestCompletedState, 1) == 0)
                    {
                        serverRequestCompleted = true;
                        serverRequestCompletedSem.Release();
                    }
                }));

                var descriptor = services.First(d => d.ServiceType == typeof(ISpatialTransactionManager));
                services.Remove(descriptor);
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var inner = new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>());
                    return new InstrumentedSpatialTransactionManager(
                        inner,
                        onRollback: ex =>
                        {
                            serverRollbackException = ex;
                            if (ex == null)
                            {
                                serverRollbackSucceeded = true;
                            }
                            serverRollbackCompleted = true;
                            serverRollbackCompletedSem.Release();
                            return Task.CompletedTask;
                        });
                });
            });
        });

        var customClient = customFactory.CreateClient();
        customClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        Task<HttpResponseMessage>? putTask = null;
        var clientCts = new CancellationTokenSource();

        try
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = (line, pos, b, internalCts, ext) =>
            {
                seamEnteredSem.Release();

                // Trigger external cancellation mid-flight during computation
                clientCts.Cancel();

                // Deterministically observe that the external cancellation token actually reached the server seam
                if (ext.WaitHandle.WaitOne(TimeSpan.FromSeconds(5)))
                {
                    extCancelledObserved = ext.IsCancellationRequested;
                }
                extTokenCanceledAtSeamSem.Release();

                ext.ThrowIfCancellationRequested();
                return Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([]);
            };

            var updateLine = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.03);
            var request = new UpdatePlantingRowRequest("Hàng Bị Hủy", updateLine, initialRowVersion);

            // Act: Client-side request throws OperationCanceledException upon external cancellation
            Assert.CatchAsync<OperationCanceledException>(async () =>
            {
                var responseTask = customClient.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows/{rowId}", request, clientCts.Token);
                putTask = responseTask;
                await responseTask;
            });

            // Assert: Server-side pipeline must enter seam, observe external cancellation, and finish rollback
            var seamReached = await seamEnteredSem.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(seamReached, Is.True, "Server seam must be entered.");

            var extTokenReached = await extTokenCanceledAtSeamSem.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(extTokenReached, Is.True, "Server seam must observe cancellation check.");
            Assert.That(extCancelledObserved, Is.True, "Server seam must observe cancellation on the external token.");

            var rollbackDone = await serverRollbackCompletedSem.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(rollbackDone, Is.True, "Server SpatialTransactionScope must execute rollback before database inspection.");
            Assert.That(serverRollbackException, Is.Null, "Server rollback must not throw any exception.");
            Assert.That(serverRollbackSucceeded, Is.True, "Server rollback must complete successfully.");
            Assert.That(serverRollbackCompleted, Is.True, "Server rollback completion callback must have run.");

            // Assert: Snapshot in SQL Server proves complete state preservation (name, geometry, positions, audit)
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowInDb = await verifyDb.PlantingRows.AsNoTracking().FirstAsync(r => r.Id == rowId);
            var positionsInDb = await verifyDb.PlantPositions.AsNoTracking()
                .Where(p => p.PlantingRowId == rowId)
                .ToListAsync();
            var audits = await verifyDb.ChangeHistories.AsNoTracking()
                .Where(h => h.EntityType == "PlantingRow" && h.EntityId == rowId && h.Action == "Update")
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(rowInDb.RowName, Is.EqualTo(initialRowName), "Row name must remain unchanged after cancellation rollback.");
                Assert.That(rowInDb.RowLineGeometry.EqualsExact(initialLine), Is.True, "Row geometry must remain exactly unchanged after cancellation rollback.");
                Assert.That(RowVersionHelper.ToBase64(rowInDb.RowVersion), Is.EqualTo(initialRowVersion), "RowVersion must remain unchanged after cancellation rollback.");
                Assert.That(positionsInDb, Has.Count.EqualTo(1), "Positions count must remain exactly preserved.");
                Assert.That(positionsInDb[0].Coordinates.EqualsExact(initialPosCoords), Is.True, "Position coordinates must remain preserved.");
                Assert.That(audits, Is.Empty, "Zero audit records must be persisted when request is canceled externally.");
            });
        }
        finally
        {
            var serverDrained = putTask == null || serverRequestCompleted;
            if (putTask != null && !serverDrained)
            {
                serverDrained = await serverRequestCompletedSem.WaitAsync(TimeSpan.FromSeconds(5));
            }

            if (serverDrained)
            {
                GeodeticDistanceCalculator.ComputeRunnerSeam = null;
                if (putTask != null)
                {
                    try { await putTask; } catch (OperationCanceledException) { } catch { }
                }

                clientCts.Dispose();
                customClient.Dispose();
                await customFactory.DisposeAsync();
                seamEnteredSem.Dispose();
                extTokenCanceledAtSeamSem.Dispose();
                serverRollbackCompletedSem.Dispose();
                serverRequestCompletedSem.Dispose();
            }
            else
            {
                _hasUndrainedServerRequest = true;
                Assert.Fail("Server-side request pipeline must completely drain within deadline before test teardown.");
            }
        }
    }

    [Test]
    public async Task ConcurrentZoneShrinkAndRowWrite_AreSerializedBySpatialAdvisoryLock_PreventingPhantomContainment()
    {
        // Arrange: Setup orchard and initial zone [105.71, 10.01] to [105.75, 10.05]
        var (client, orchard, zone, _) = await SetupOwnerOrchardAndZoneAsync();
        string zoneRowVersion;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneInDb = await db.Zones.FirstAsync(z => z.Id == zone.Id);
            zoneRowVersion = RowVersionHelper.ToBase64(zoneInDb.RowVersion);
        }

        // Operation 1: PUT /api/orchards/{orchardId}/zones/{zoneId} - Shrink zone to [105.71, 10.01] to [105.73, 10.05]
        var shrunkPolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.05);
        var shrinkZoneReq = new UpdateZoneRequest("Khu Co Hep", shrunkPolygon, zoneRowVersion);

        // Operation 2: POST /api/orchards/{orchardId}/zones/{zoneId}/rows - Create row at [105.735, 10.02] to [105.745, 10.02]
        // This row is INSIDE initial zone [105.71..105.75] but OUTSIDE shrunk zone [105.71..105.73]
        var rowLine = CreateGeoJsonLineString(105.735, 10.02, 105.745, 10.02);
        var createRowReq = new CreatePlantingRowRequest("Hàng Race Co Hẹp", rowLine);

        // Deterministic contention coordination primitives:
        // Op 1 (Shrink) acquires the spatial advisory lock, signals op1LockAcquiredSem, and holds it until released.
        // Op 2 (CreateRow) starts, attempts to acquire the lock, and blocks in SQL Server.
        // The test verifies Op 2 is actively blocked waiting for the lock via sys.dm_tran_locks before releasing Op 1.
        using var op1LockAcquiredSem = new SemaphoreSlim(0, 1);
        using var op2BeforeBeginSem = new SemaphoreSlim(0, 1);
        using var op2LockAcquiredSem = new SemaphoreSlim(0, 1);
        using var releaseOp1HoldSem = new SemaphoreSlim(0, 1);
        var lockContentionConfirmed = false;
        var opCounter = 0;
        var op1Holding = true;
        var op2AcquiredWhileOp1Holding = false;

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.First(d => d.ServiceType == typeof(ISpatialTransactionManager));
                services.Remove(descriptor);
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var inner = new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>());
                    return new InstrumentedSpatialTransactionManager(
                        inner,
                        beforeBegin: orchardId =>
                        {
                            var currentOp = Interlocked.Increment(ref opCounter);
                            if (currentOp == 2)
                            {
                                op2BeforeBeginSem.Release();
                            }
                            return Task.CompletedTask;
                        },
                        afterLockAcquired: async (orchardId, scope) =>
                        {
                            if (opCounter == 1 && scope.IsAcquired)
                            {
                                // Operation 1 has acquired the spatial lock. Signal and hold until coordination confirms Op 2 is waiting.
                                op1LockAcquiredSem.Release();
                                var holdReleased = await releaseOp1HoldSem.WaitAsync(TimeSpan.FromSeconds(10));
                                if (!holdReleased)
                                {
                                    throw new TimeoutException("Operation 1 lock hold timed out waiting for releaseOp1HoldSem.");
                                }
                            }
                            else if (opCounter >= 2 && scope.IsAcquired)
                            {
                                if (op1Holding)
                                {
                                    op2AcquiredWhileOp1Holding = true;
                                }
                                op2LockAcquiredSem.Release();
                            }
                        });
                });
            });
        });

        using var customClient = customFactory.CreateClient();
        customClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        Task<HttpResponseMessage>? taskShrink = null;
        Task<HttpResponseMessage>? taskCreateRow = null;

        try
        {
            // Act: Start Operation 1 (Shrink Zone)
            taskShrink = customClient.PutAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}", shrinkZoneReq);

            // 1. Wait deterministically for Operation 1 to acquire the exclusive spatial lock
            var op1Acquired = await op1LockAcquiredSem.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(op1Acquired, Is.True, "Operation 1 must acquire the spatial advisory lock.");

            // 2. While Operation 1 is actively holding the spatial lock, start Operation 2 (Create Row)
            taskCreateRow = customClient.PostAsJsonAsync($"/api/orchards/{orchard.Id}/zones/{zone.Id}/rows", createRowReq);

            // 3. Confirm Operation 2 entered BeginSpatialTransactionAsync and attempted to acquire the lock
            var op2Entered = await op2BeforeBeginSem.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(op2Entered, Is.True, "Operation 2 must attempt to begin spatial transaction.");

            // 4. Prove real SQL contention: Query SQL Server sys.dm_tran_locks to verify Op 2 is in request_status = 'WAIT'
            // for the exclusive application lock on Orchard_Spatial_{orchardId:N}
            var sqlLockContended = await IsSqlLockContendedAsync(customFactory.Services, orchard.Id, TimeSpan.FromSeconds(5));
            Assert.That(sqlLockContended, Is.True,
                "SQL Server sys.dm_tran_locks must observe Op 2 in request_status = 'WAIT' for the Orchard_Spatial advisory lock.");
            lockContentionConfirmed = true;

            // 5. Release Operation 1 so it commits, which releases the spatial advisory lock
            op1Holding = false;
            releaseOp1HoldSem.Release();

            // 6. Verify Operation 2 unblocks and acquires lock AFTER Op 1 released it
            var op2Acquired = await op2LockAcquiredSem.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(op2Acquired, Is.True, "Operation 2 must acquire the spatial advisory lock after Operation 1 releases it.");
            Assert.That(op2AcquiredWhileOp1Holding, Is.False,
                "Operation 2 must never acquire the spatial lock while Operation 1 is still holding it.");

            // 7. Await both operations to complete
            var shrinkResponse = await taskShrink;
            var createRowResponse = await taskCreateRow;

            // Assert: Serialization and phantom containment invariants
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var finalZone = await verifyDb.Zones.AsNoTracking().FirstAsync(z => z.Id == zone.Id);
            var rowsInZone = await verifyDb.PlantingRows.AsNoTracking().Where(r => r.ZoneId == zone.Id).ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(lockContentionConfirmed, Is.True, "Spatial advisory lock contention must be deterministically proven.");
                Assert.That(shrinkResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), "Operation 1 (Shrink) must succeed with 200 OK.");
                Assert.That(createRowResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest),
                    "Operation 2 (CreateRow) must be rejected with 400 Bad Request because the zone was shrunk before row insertion.");

                // Spatial invariant: Zero phantom containment - every row in DB must be fully covered by the zone polygon in DB
                foreach (var r in rowsInZone)
                {
                    Assert.That(finalZone.ZonePolygon.Covers(r.RowLineGeometry), Is.True,
                        "Phantom containment violation prevented: row must never exist outside its zone polygon in the database.");
                }
            });
        }
        finally
        {
            op1Holding = false;
            try { releaseOp1HoldSem.Release(); } catch (SemaphoreFullException) { }
            if (taskShrink != null) { try { await taskShrink; } catch { } }
            if (taskCreateRow != null) { try { await taskCreateRow; } catch { } }
        }
    }

    private static async Task<bool> IsSqlLockContendedAsync(
        IServiceProvider services,
        Guid orchardId,
        TimeSpan timeout)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync();
        }

        var resourceName = $"Orchard_Spatial_{orchardId:N}";
        // SQL Server sys.dm_tran_locks formats APPLICATION resource_description as:
        // <DbPrincipalId>:[<up to 32 characters>]:(<hash_value>)
        // Matching must use CHARINDEX with the bracketed prefix and scope to the current database:
        var resourcePrefix = resourceName[..Math.Min(32, resourceName.Length)];
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT COUNT(*)
                FROM sys.dm_tran_locks
                WHERE resource_type = 'APPLICATION'
                  AND resource_database_id = DB_ID()
                  AND CHARINDEX('[' + @resourcePrefix + ']:(', resource_description) > 0
                  AND request_status = 'WAIT'
                  AND request_session_id <> @@SPID";
            var param = cmd.CreateParameter();
            param.ParameterName = "@resourcePrefix";
            param.Value = resourcePrefix;
            cmd.Parameters.Add(param);

            var count = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            if (count > 0)
            {
                return true;
            }

            await Task.Delay(50);
        }

        return false;
    }

    private sealed class InstrumentedSpatialTransactionManager(
        ISpatialTransactionManager inner,
        Func<Guid, Task>? beforeBegin = null,
        Func<Guid, ISpatialTransactionScope, Task>? afterLockAcquired = null,
        Func<Exception?, Task>? onRollback = null) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            if (beforeBegin != null)
            {
                await beforeBegin(orchardId);
            }

            var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);

            if (afterLockAcquired != null)
            {
                await afterLockAcquired(orchardId, scope);
            }

            return new InstrumentedScope(scope, onRollback);
        }

        private sealed class InstrumentedScope(
            ISpatialTransactionScope innerScope,
            Func<Exception?, Task>? onRollback) : ISpatialTransactionScope
        {
            public bool IsAcquired => innerScope.IsAcquired;

            public Task CommitAsync(CancellationToken ct = default) => innerScope.CommitAsync(ct);

            public async Task RollbackAsync(CancellationToken ct = default)
            {
                Exception? rollbackException = null;
                try
                {
                    await innerScope.RollbackAsync(ct);
                }
                catch (Exception ex)
                {
                    rollbackException = ex;
                    throw;
                }
                finally
                {
                    if (onRollback != null)
                    {
                        await onRollback(rollbackException);
                    }
                }
            }

            public ValueTask DisposeAsync() => innerScope.DisposeAsync();
        }
    }

    private sealed class ServerRequestCompletionStartupFilter(
        Action onRequestCompleted) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    try
                    {
                        await nextMiddleware();
                    }
                    finally
                    {
                        onRequestCompleted();
                    }
                });
                next(app);
            };
        }
    }
}
