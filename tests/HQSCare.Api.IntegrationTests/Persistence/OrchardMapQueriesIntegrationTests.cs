using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class OrchardMapQueriesIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1), new Coordinate(x2, y1), new Coordinate(x2, y2),
            new Coordinate(x1, y2), new Coordinate(x1, y1)
        ]);

    private async Task<Guid> SeedOwnerAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        return await TestAuthHelpers.SeedUserAsync(
            _factory, $"map_owner_{unique}", $"map_owner_{unique}@hqscare.com", "StrongPassword123!");
    }

    private async Task<Guid> SeedOrchardAsync(Guid ownerId, Polygon? boundary)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"MAP-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Map Orchard", "Map Address", ownerId: ownerId);
        if (boundary is not null)
        {
            var result = orchard.UpdateBoundary(boundary);
            Assert.That(result.IsSuccess, Is.True, "Test boundary must be valid.");
        }

        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task<OrchardMapHeaderDto?> GetOrchardByOwnerIdAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IOrchardMapQueries>();
        return await queries.GetOrchardByOwnerIdAsync(ownerId);
    }

    [Test]
    public async Task GetOrchardByOwnerIdAsync_WhenOwnerHasOrchard_ReturnsHeaderWithBoundary()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.12, 10.34, 106.56, 10.78));

        var header = await GetOrchardByOwnerIdAsync(ownerId);

        Assert.That(header, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(header!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(header.OrchardName, Is.EqualTo("Map Orchard"));
            Assert.That(header.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(header.Boundary, Is.Not.Null);
            Assert.That(header.Boundary!.Type, Is.EqualTo("Polygon"));
            Assert.That(header.Boundary.Coordinates, Has.Count.EqualTo(1));
            Assert.That(header.Boundary.Coordinates[0], Has.Count.EqualTo(5));
            Assert.That(header.Boundary.Coordinates[0][0][0], Is.EqualTo(106.12));
            Assert.That(header.Boundary.Coordinates[0][0][1], Is.EqualTo(10.34));
        });
    }

    [Test]
    public async Task GetOrchardByOwnerIdAsync_WhenOrchardBelongsToAnotherOwner_ReturnsNull()
    {
        var otherOwnerId = await SeedOwnerAsync();
        var otherOrchardId = await SeedOrchardAsync(otherOwnerId, CreatePolygon(106.0, 10.0, 106.5, 10.5));
        var callerId = await SeedOwnerAsync();

        var callerHeader = await GetOrchardByOwnerIdAsync(callerId);
        var otherHeader = await GetOrchardByOwnerIdAsync(otherOwnerId);

        Assert.Multiple(() =>
        {
            Assert.That(callerHeader, Is.Null, "A caller without an orchard must not see another owner's orchard.");
            Assert.That(otherHeader?.OrchardId, Is.EqualTo(otherOrchardId));
        });
    }

    [Test]
    public async Task GetOrchardByOwnerIdAsync_WhenBoundaryNotConfigured_ReturnsNullBoundary()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, boundary: null);

        var header = await GetOrchardByOwnerIdAsync(ownerId);

        Assert.That(header, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(header!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(header.Boundary, Is.Null);
        });
    }

    private static LineString CreateLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([new Coordinate(x1, y1), new Coordinate(x2, y2)]);

    private static Point CreatePoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private sealed record SeededLayout(Guid OrchardId, Guid ZoneId, Guid RowId, Guid PositionId, Guid? PlantId);

    private async Task<SeededLayout> SeedLayoutAsync(Guid orchardId, double x, double y, bool withPlant = true, bool plantEnded = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, "Phuc Trach Pomelo");
        var zoneLegacyCode = ($"ZN-{suffix}").Trim().ToUpperInvariant();
        var zone = Zone.Create(orchardId, "Zone 1", CreatePolygon(x, y, x + 0.05, y + 0.05));
        var rowLegacyCode = ($"ROW-{suffix}").Trim().ToUpperInvariant();
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateLineString(x + 0.01, y + 0.01, x + 0.04, y + 0.04));
        var position = PlantPosition.Create(row.Id, 1, CreatePoint(x + 0.02, y + 0.02));

        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{suffix}");
        db.Varieties.Add(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{suffix}");
        db.Zones.Add(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
        db.PlantPositions.Add(position);

        Guid? plantId = null;
        var today = PlantSpatialSeeder.VietnamToday();
        if (withPlant)
        {
            var plantResult = Plant.Create(position.Id, variety.Id, today.AddDays(-30), today);
            Assert.That(plantResult.IsSuccess, Is.True, "Seed plant must be valid.");
            var plant = plantResult.Value;
            if (plantEnded)
            {
                var endResult = plant.EndPlant(PlantLifecycleStatus.Dead, today.AddDays(-1), "Plant died.", today);
                Assert.That(endResult.IsSuccess, Is.True, "End plant must succeed.");
            }

            db.Plants.Add(plant);
            plantId = plant.Id;
        }

        await db.SaveChangesAsync();
        return new SeededLayout(orchardId, zone.Id, row.Id, position.Id, plantId);
    }

    private async Task<OrchardMapLayersDto> GetMapLayersAsync(
        Guid orchardId,
        IReadOnlyCollection<OrchardMapLayer> layers,
        MapBoundingBox? area = null)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IOrchardMapQueries>();
        return await queries.GetMapLayersAsync(orchardId, layers, area, PlantSpatialSeeder.VietnamToday());
    }

    private static readonly OrchardMapLayer[] _allLayers =
    [
        OrchardMapLayer.Boundary,
        OrchardMapLayer.Zones,
        OrchardMapLayer.Rows,
        OrchardMapLayer.Positions
    ];

    [Test]
    public async Task GetMapLayersAsync_WithAllLayers_ReturnsZonesRowsAndPositionsOfOrchardOnly()
    {
        var ownerA = await SeedOwnerAsync();
        var orchardAId = await SeedOrchardAsync(ownerA, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layoutA = await SeedLayoutAsync(orchardAId, 106.1, 10.1);

        var ownerB = await SeedOwnerAsync();
        var orchardBId = await SeedOrchardAsync(ownerB, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        await SeedLayoutAsync(orchardBId, 106.1, 10.1);

        var result = await GetMapLayersAsync(orchardAId, _allLayers);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones, Has.Count.EqualTo(1));
            Assert.That(result.Zones[0].Id, Is.EqualTo(layoutA.ZoneId));
            Assert.That(result.Rows, Has.Count.EqualTo(1));
            Assert.That(result.Rows[0].Id, Is.EqualTo(layoutA.RowId));
            Assert.That(result.Positions, Has.Count.EqualTo(1));
            Assert.That(result.Positions[0].Id, Is.EqualTo(layoutA.PositionId));
            Assert.That(result.TruncatedLayers, Is.Empty);
        });
    }

    [Test]
    public async Task GetMapLayersAsync_WithOnlyZonesLayer_ReturnsEmptyRowsAndPositions()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId, 106.1, 10.1);

        var result = await GetMapLayersAsync(orchardId, [OrchardMapLayer.Zones]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones, Has.Count.EqualTo(1));
            Assert.That(result.Zones[0].Id, Is.EqualTo(layout.ZoneId));
            Assert.That(result.Rows, Is.Empty);
            Assert.That(result.Positions, Is.Empty);
            Assert.That(result.TruncatedLayers, Is.Empty);
        });
    }

    [Test]
    public async Task GetMapLayersAsync_WithArea_ExcludesObjectsOutsideArea()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout1 = await SeedLayoutAsync(orchardId, 106.1, 10.1);
        await SeedLayoutAsync(orchardId, 106.5, 10.5);

        var area = new MapBoundingBox(106.05, 10.05, 106.2, 10.2);
        var result = await GetMapLayersAsync(orchardId, _allLayers, area);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones, Has.Count.EqualTo(1));
            Assert.That(result.Zones[0].Id, Is.EqualTo(layout1.ZoneId));
            Assert.That(result.Rows, Has.Count.EqualTo(1));
            Assert.That(result.Rows[0].Id, Is.EqualTo(layout1.RowId));
            Assert.That(result.Positions, Has.Count.EqualTo(1));
            Assert.That(result.Positions[0].Id, Is.EqualTo(layout1.PositionId));
        });
    }

    [Test]
    public async Task GetMapLayersAsync_ReturnsGeometryAsLongitudeLatitude()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        await SeedLayoutAsync(orchardId, 106.1, 10.1);

        var result = await GetMapLayersAsync(orchardId, _allLayers);

        Assert.Multiple(() =>
        {
            Assert.That(result.Positions, Has.Count.EqualTo(1));
            Assert.That(result.Positions[0].Location.Type, Is.EqualTo("Point"));
            Assert.That(result.Positions[0].Location.Coordinates[0], Is.EqualTo(106.12).Within(0.0001));
            Assert.That(result.Positions[0].Location.Coordinates[1], Is.EqualTo(10.12).Within(0.0001));

            Assert.That(result.Rows, Has.Count.EqualTo(1));
            Assert.That(result.Rows[0].Line.Type, Is.EqualTo("LineString"));

            Assert.That(result.Zones, Has.Count.EqualTo(1));
            Assert.That(result.Zones[0].Polygon.Type, Is.EqualTo("Polygon"));
        });
    }

    [Test]
    public async Task GetMapLayersAsync_WhenPositionHasActivePlant_ReturnsCurrentPlantWithVarietyName()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId, 106.1, 10.1, withPlant: true, plantEnded: false);

        var result = await GetMapLayersAsync(orchardId, _allLayers);

        Assert.That(result.Positions, Has.Count.EqualTo(1));
        var currentPlant = result.Positions[0].CurrentPlant;
        Assert.That(currentPlant, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(currentPlant!.Id, Is.EqualTo(layout.PlantId));
            Assert.That(currentPlant.VarietyName, Is.EqualTo("Phuc Trach Pomelo"));
            Assert.That(currentPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        });
    }

    [Test]
    public async Task GetMapLayersAsync_WhenPositionPlantEnded_ReturnsNullCurrentPlant()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        await SeedLayoutAsync(orchardId, 106.1, 10.1, withPlant: true, plantEnded: true);

        var result = await GetMapLayersAsync(orchardId, _allLayers);

        Assert.That(result.Positions, Has.Count.EqualTo(1));
        Assert.That(result.Positions[0].CurrentPlant, Is.Null);
    }

    [Test]
    public async Task GetMapLayersAsync_WhenZonesExceedLimit_ReturnsLimitAndMarksZonesTruncated()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 501; i++)
            {
                var x = 106.0 + (i % 30) * 0.002;
                var y = 10.0 + (i / 30) * 0.002;
                var zoneLegacyCode = ($"ZN-{i:D3}").Trim().ToUpperInvariant();
                var zone = Zone.Create(orchardId, $"Zone {i}", CreatePolygon(x, y, x + 0.001, y + 0.001));
                db.Zones.Add(zone);
                db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
            }

            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId, [OrchardMapLayer.Zones]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones, Has.Count.EqualTo(500));
            Assert.That(result.TruncatedLayers, Is.EquivalentTo([OrchardMapLayer.Zones]));
        });
    }
}
