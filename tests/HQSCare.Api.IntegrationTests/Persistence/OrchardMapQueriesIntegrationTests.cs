using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.OrchardMap.Common;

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

        var orchard = MemberOrchard.Create($"Map Orchard {ownerId:N}", "Map Address", ownerId: ownerId);
        if (boundary is not null)
        {
            var result = orchard.UpdateBoundary(boundary);
            Assert.That(result.IsSuccess, Is.True, "Test boundary must be valid.");
        }

        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"MAP-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
#endif
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task<OrchardMapHeaderResponse?> GetOrchardByOwnerIdAsync(Guid ownerId)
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
            Assert.That(header.OrchardName, Is.EqualTo($"Map Orchard {ownerId:N}"));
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
        var zone = Zone.Create(orchardId, $"Zone {suffix}", CreatePolygon(x, y, x + 0.05, y + 0.05));
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateLineString(x + 0.01, y + 0.01, x + 0.04, y + 0.04));
        var position = PlantPosition.Create(row.Id, 1, CreatePoint(x + 0.02, y + 0.02));

        await db.AddRangeAsync(fruitType, variety, zone, row, position);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{suffix}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{suffix}");
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN-{suffix}".Trim().ToUpperInvariant();
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"ROW-{suffix}".Trim().ToUpperInvariant();
#endif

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

    private async Task<OrchardMapLayersResponse> GetMapLayersAsync(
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
                var zone = Zone.Create(orchardId, $"Zone {i}", CreatePolygon(x, y, x + 0.001, y + 0.001));
                db.Zones.Add(zone);
#if !NAME_KEY_DROP
                db.Entry(zone).Property<string>("ZoneCode").CurrentValue = ($"ZN-{i:D3}").Trim().ToUpperInvariant();
#endif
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

    [Test]
    public async Task GetMapLayersAsync_WhenPositionsExceedLimitWithActivePlants_Returns5000WithIndicatorsAndMarksPositionsTruncated()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var today = PlantSpatialSeeder.VietnamToday();

        Guid pos1Id;
        Guid pos5001Id;
        Guid plant1Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);

            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruitType.Id, "Cat Hoa Loc");
            var zone = Zone.Create(orchardId, "Zone 1", CreatePolygon(106.05, 10.05, 106.95, 10.95));
            var row = PlantingRow.Create(zone.Id, "Row 1", CreateLineString(106.1, 10.1, 106.9, 10.1));
            await db.AddRangeAsync(fruitType, variety, zone, row);
#if !NAME_KEY_DROP
            var suffix = Guid.NewGuid().ToString("N")[..8];
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{suffix}");
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{suffix}");
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-001";
            db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-0001";
#endif
            await db.SaveChangesAsync();

            var firstPos = default(PlantPosition);
            var lastPos = default(PlantPosition);
            for (var i = 1; i <= 5001; i++)
            {
                var pos = PlantPosition.Create(row.Id, i, CreatePoint(106.1 + (i * 0.0001), 10.1));
                db.PlantPositions.Add(pos);
                if (i == 1)
                {
                    firstPos = pos;
                }
                else if (i == 5001)
                {
                    lastPos = pos;
                }

                if (i % 500 == 0 || i == 5001)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }

            pos1Id = firstPos!.Id;
            pos5001Id = lastPos!.Id;

            var plant1 = Plant.Create(pos1Id, variety.Id, today.AddDays(-10), today).Value;
            var plant5001 = Plant.Create(pos5001Id, variety.Id, today.AddDays(-10), today).Value;
            await db.Plants.AddRangeAsync(plant1, plant5001);
            await db.SaveChangesAsync();
            plant1Id = plant1.Id;

            var loadedZone = await db.Zones.SingleAsync(z => z.Id == zone.Id);
            var loadedPlant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == plant1Id);
            var loadedPlant5001 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == plant5001.Id);

            var finding1 = Finding.Create(orchardId, today, InspectionScope.Plant, "Finding on first position.", affectedPlantId: loadedPlant1.Id, affectedPlant: loadedPlant1).Value;
            var task1 = CareTask.CreateCorrective(orchardId, finding1.Id, "Task on first position.", CareTaskTargetScope.Plant, today, finding: finding1, targetPlantId: loadedPlant1.Id, targetPlant: loadedPlant1).Value;

            var finding5001 = Finding.Create(orchardId, today, InspectionScope.Plant, "Finding on truncated position.", affectedPlantId: loadedPlant5001.Id, affectedPlant: loadedPlant5001).Value;
            var task5001 = CareTask.CreateCorrective(
                orchardId, finding5001.Id, "Task on truncated position.", CareTaskTargetScope.SpecificPlants, today,
                targetZoneId: loadedZone.Id, targetZone: loadedZone, finding: finding5001, specificPlants: [loadedPlant5001]).Value;

            await db.Findings.AddRangeAsync(finding1, finding5001);
            await db.CareTasks.AddRangeAsync(task1, task5001);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId, [OrchardMapLayer.Positions]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Positions, Has.Count.EqualTo(5000));
            Assert.That(result.TruncatedLayers, Is.EquivalentTo([OrchardMapLayer.Positions]));
            Assert.That(result.Positions[0].Id, Is.EqualTo(pos1Id));
            Assert.That(result.Positions[0].CurrentPlant?.Id, Is.EqualTo(plant1Id));
            Assert.That(result.Positions[0].CareAttentionCount, Is.EqualTo(1));
            Assert.That(result.Positions[0].UnresolvedFindingCount, Is.EqualTo(1));
            Assert.That(result.Positions[^1].PositionCode, Is.EqualTo(5000));
            Assert.That(result.Positions.All(p => p.Id != pos5001Id), Is.True);
        });
    }
}
