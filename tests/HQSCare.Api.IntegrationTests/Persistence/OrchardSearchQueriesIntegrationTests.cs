using HQSCare.Api.IntegrationTests.Common;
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
public class OrchardSearchQueriesIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static readonly OrchardObjectType[] _allTypes =
    [
        OrchardObjectType.Zone,
        OrchardObjectType.Row,
        OrchardObjectType.Position,
        OrchardObjectType.Plant
    ];

    // The behaviour under test is Vietnamese diacritic matching, so this one variety name is Vietnamese ("Bưởi Diễn"); ADR-015 exception agreed in plan Issues #11.
    private const string _vietnameseVarietyName = "B\u01B0\u1EDFi Di\u1EC5n";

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

    private sealed record SeededLayout(Guid ZoneId, Guid RowId, Guid PositionId, Guid PlantId);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1), new Coordinate(x2, y1), new Coordinate(x2, y2),
            new Coordinate(x1, y2), new Coordinate(x1, y1)
        ]);

    private static LineString CreateLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([new Coordinate(x1, y1), new Coordinate(x2, y2)]);

    private static Point CreatePoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private async Task<Guid> SeedOrchardAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var ownerId = await TestAuthHelpers.SeedUserAsync(
            _factory, $"search_owner_{unique}", $"search_owner_{unique}@hqscare.com", "StrongPassword123!");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchard = MemberOrchard.Create($"SRC-{unique}", "Search Orchard", "Search Address", ownerId: ownerId);
        var boundaryResult = orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
        Assert.That(boundaryResult.IsSuccess, Is.True, "Test boundary must be valid.");

        await db.MemberOrchards.AddAsync(orchard);
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task<Guid> SeedVarietyAsync(string varietyCode = "VR-PT", string varietyName = "Phuc Trach Pomelo")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var fruitType = FruitType.Create($"FT-{Guid.NewGuid().ToString("N")[..8]}", $"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, varietyCode, varietyName);

        db.FruitTypes.Add(fruitType);
        db.Varieties.Add(variety);
        await db.SaveChangesAsync();
        return variety.Id;
    }

    private async Task<SeededLayout> SeedLayoutAsync(
        Guid orchardId,
        Guid varietyId,
        double x,
        double y,
        string zoneCode = "ZN-A",
        string zoneName = "North Zone",
        string rowCode = "ROW-A",
        string rowName = "First Row",
        int positionCode = 1,
        PlantLifecycleStatus? endedStatus = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var zone = Zone.Create(orchardId, zoneCode, zoneName, CreatePolygon(x, y, x + 0.05, y + 0.05));
        var row = PlantingRow.Create(zone.Id, rowCode, rowName, CreateLineString(x + 0.01, y + 0.01, x + 0.04, y + 0.04));
        var position = PlantPosition.Create(row.Id, positionCode, CreatePoint(x + 0.02, y + 0.02));
        var plantResult = Plant.Create(position.Id, varietyId, today.AddDays(-30), today);
        Assert.That(plantResult.IsSuccess, Is.True, "Seed plant must be valid.");
        var plant = plantResult.Value;
        if (endedStatus is { } status)
        {
            var endResult = plant.EndPlant(status, today.AddDays(-1), "Plant ended.", today);
            Assert.That(endResult.IsSuccess, Is.True, "End plant must succeed.");
        }

        db.Zones.Add(zone);
        db.PlantingRows.Add(row);
        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        await db.SaveChangesAsync();
        return new SeededLayout(zone.Id, row.Id, position.Id, plant.Id);
    }

    private async Task<Guid> SeedRowWithPlantedPositionsAsync(Guid orchardId, Guid varietyId, IReadOnlyList<int> positionCodes)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var zone = Zone.Create(orchardId, "ZN-BIG", "Big Zone", CreatePolygon(106.1, 10.1, 106.9, 10.9));
        var row = PlantingRow.Create(zone.Id, "ROW-BIG", "Long Row", CreateLineString(106.11, 10.11, 106.89, 10.11));
        db.Zones.Add(zone);
        db.PlantingRows.Add(row);

        foreach (var code in positionCodes)
        {
            var position = PlantPosition.Create(row.Id, code, CreatePoint(106.11 + code * 0.0005, 10.11));
            var plantResult = Plant.Create(position.Id, varietyId, today.AddDays(-30), today);
            Assert.That(plantResult.IsSuccess, Is.True, "Seed plant must be valid.");
            db.PlantPositions.Add(position);
            db.Plants.Add(plantResult.Value);
        }

        await db.SaveChangesAsync();
        return row.Id;
    }

    private async Task<MapSearchItemsDto> SearchAsync(
        Guid orchardId,
        string? searchTerm = null,
        Guid? zoneId = null,
        Guid? rowId = null,
        Guid? varietyId = null,
        PlantLifecycleStatus[]? lifecycleStatuses = null,
        OrchardObjectType[]? objectTypes = null)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IOrchardMapQueries>();
        var criteria = new OrchardSearchCriteria(
            searchTerm,
            zoneId,
            rowId,
            varietyId,
            lifecycleStatuses ?? [],
            objectTypes ?? _allTypes);
        return await queries.SearchAsync(orchardId, criteria);
    }

    [Test]
    public async Task SearchAsync_BySearchTerm_MatchesZoneAndRowCodesCaseInsensitively()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneCode: "ZN-K7", zoneName: "Zone A", rowCode: "ROW-K7", rowName: "Row A");

        var result = await SearchAsync(orchardId, searchTerm: "k7");

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones.Select(z => z.Id), Is.EqualTo(new[] { layout.ZoneId }));
            Assert.That(result.Rows.Select(r => r.Id), Is.EqualTo(new[] { layout.RowId }));
            Assert.That(result.Positions, Is.Empty);
            Assert.That(result.Plants, Is.Empty);
        });
    }

    [Test]
    public async Task SearchAsync_BySearchTerm_MatchesOnlyTheObjectsOwnText()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, rowCode: "ROW-Q5");

        var result = await SearchAsync(orchardId, searchTerm: "row-q5");

        Assert.Multiple(() =>
        {
            Assert.That(result.Rows.Select(r => r.Id), Is.EqualTo(new[] { layout.RowId }));
            Assert.That(result.Zones, Is.Empty, "The zone of the row does not contain the search term.");
            Assert.That(result.Positions, Is.Empty, "Positions of the row must not match the row code.");
            Assert.That(result.Plants, Is.Empty, "Plants of the row must not match the row code.");
        });
    }

    [Test]
    public async Task SearchAsync_BySearchTermWithoutDiacritics_MatchesVarietyNameWithDiacritics()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync("VR-BD", _vietnameseVarietyName);
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);

        var lowerCase = await SearchAsync(orchardId, searchTerm: "buoi dien");
        var upperCase = await SearchAsync(orchardId, searchTerm: "BUOI");

        Assert.Multiple(() =>
        {
            Assert.That(lowerCase.Plants.Select(p => p.Id), Is.EqualTo(new[] { layout.PlantId }));
            Assert.That(lowerCase.Plants.Single().VarietyName, Is.EqualTo(_vietnameseVarietyName));
            Assert.That(upperCase.Plants.Select(p => p.Id), Is.EqualTo(new[] { layout.PlantId }));
        });
    }

    [Test]
    public async Task SearchAsync_BySearchTermWithDiacritics_MatchesVarietyName()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync("VR-BD", _vietnameseVarietyName);
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);

        var result = await SearchAsync(orchardId, searchTerm: "b\u01B0\u1EDFi");

        Assert.That(result.Plants.Select(p => p.Id), Is.EqualTo(new[] { layout.PlantId }));
    }

    [Test]
    public async Task SearchAsync_ByNumericSearchTerm_MatchesPositionCode()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var matching = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneCode: "ZN-A", positionCode: 7);
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneCode: "ZN-B", positionCode: 8);

        var result = await SearchAsync(orchardId, searchTerm: "7");

        Assert.Multiple(() =>
        {
            Assert.That(result.Positions.Select(p => p.Id), Is.EqualTo(new[] { matching.PositionId }));
            Assert.That(result.Positions.Single().PositionCode, Is.EqualTo(7));
        });
    }

    [Test]
    public async Task SearchAsync_ByNonNumericSearchTerm_ReturnsNoPositions()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneCode: "ZN-A");

        var result = await SearchAsync(orchardId, searchTerm: "ZN-A");

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones.Select(z => z.Id), Is.EqualTo(new[] { layout.ZoneId }));
            Assert.That(result.Positions, Is.Empty);
        });
    }

    [Test]
    public async Task SearchAsync_BySearchTermWithLikeWildcard_TreatsWildcardLiterally()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneCode: "ZN-A");

        var percent = await SearchAsync(orchardId, searchTerm: "%");
        var underscore = await SearchAsync(orchardId, searchTerm: "ZN_A");

        Assert.Multiple(() =>
        {
            Assert.That(percent.Zones, Is.Empty, "'%' must not match every zone.");
            Assert.That(percent.Rows, Is.Empty);
            Assert.That(percent.Plants, Is.Empty);
            Assert.That(underscore.Zones, Is.Empty, "'_' must not match the '-' in ZN-A.");
        });
    }

    [Test]
    public async Task SearchAsync_ByZoneId_ReturnsZoneWithItsRowsPositionsAndPlants()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var target = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneCode: "ZN-A");
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneCode: "ZN-B");

        var result = await SearchAsync(orchardId, zoneId: target.ZoneId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones.Select(z => z.Id), Is.EqualTo(new[] { target.ZoneId }));
            Assert.That(result.Rows.Select(r => r.Id), Is.EqualTo(new[] { target.RowId }));
            Assert.That(result.Positions.Select(p => p.Id), Is.EqualTo(new[] { target.PositionId }));
            Assert.That(result.Plants.Select(p => p.Id), Is.EqualTo(new[] { target.PlantId }));
        });
    }

    [Test]
    public async Task SearchAsync_ByRowId_ReturnsRowPositionsAndPlantsButNoZones()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var target = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneCode: "ZN-A");
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneCode: "ZN-B");

        var result = await SearchAsync(orchardId, rowId: target.RowId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones, Is.Empty, "A row criterion does not apply to zones.");
            Assert.That(result.Rows.Select(r => r.Id), Is.EqualTo(new[] { target.RowId }));
            Assert.That(result.Positions.Select(p => p.Id), Is.EqualTo(new[] { target.PositionId }));
            Assert.That(result.Plants.Select(p => p.Id), Is.EqualTo(new[] { target.PlantId }));
        });
    }

    [Test]
    public async Task SearchAsync_ByVarietyAndLifecycleStatus_ReturnsOnlyMatchingPlants()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyA = await SeedVarietyAsync("VR-A", "Variety A");
        var varietyB = await SeedVarietyAsync("VR-B", "Variety B");
        var activeA = await SeedLayoutAsync(orchardId, varietyA, 106.1, 10.1, zoneCode: "ZN-A");
        await SeedLayoutAsync(orchardId, varietyA, 106.3, 10.3, zoneCode: "ZN-B", endedStatus: PlantLifecycleStatus.Dead);
        await SeedLayoutAsync(orchardId, varietyB, 106.5, 10.5, zoneCode: "ZN-C");

        var result = await SearchAsync(orchardId, varietyId: varietyA, lifecycleStatuses: [PlantLifecycleStatus.Active]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Plants.Select(p => p.Id), Is.EqualTo(new[] { activeA.PlantId }));
            Assert.That(result.Zones, Is.Empty, "Plant-only criteria do not apply to zones.");
            Assert.That(result.Rows, Is.Empty, "Plant-only criteria do not apply to rows.");
            Assert.That(result.Positions, Is.Empty, "Plant-only criteria do not apply to positions.");
        });
    }

    [Test]
    public async Task SearchAsync_ByLifecycleStatus_ReturnsEndedPlantAtItsPosition()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var removed = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneCode: "ZN-A", endedStatus: PlantLifecycleStatus.Removed);
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneCode: "ZN-B");

        var result = await SearchAsync(orchardId, lifecycleStatuses: [PlantLifecycleStatus.Removed]);

        Assert.That(result.Plants, Has.Count.EqualTo(1));
        var plant = result.Plants[0];
        Assert.Multiple(() =>
        {
            Assert.That(plant.Id, Is.EqualTo(removed.PlantId));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(plant.PositionId, Is.EqualTo(removed.PositionId));
            Assert.That(plant.Location.Type, Is.EqualTo("Point"));
            Assert.That(plant.Location.Coordinates[0], Is.EqualTo(106.12).Within(0.0001));
            Assert.That(plant.Location.Coordinates[1], Is.EqualTo(10.12).Within(0.0001));
        });
    }

    [Test]
    public async Task SearchAsync_WithObjectTypesFilter_ReturnsOnlyRequestedTypes()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);

        var result = await SearchAsync(orchardId, zoneId: layout.ZoneId, objectTypes: [OrchardObjectType.Row]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Rows.Select(r => r.Id), Is.EqualTo(new[] { layout.RowId }));
            Assert.That(result.Zones, Is.Empty);
            Assert.That(result.Positions, Is.Empty);
            Assert.That(result.Plants, Is.Empty);
        });
    }

    [Test]
    public async Task SearchAsync_DoesNotReturnAnotherOrchardsObjects()
    {
        var sharedVarietyId = await SeedVarietyAsync("VR-1", "Shared Variety");
        var ownOrchardId = await SeedOrchardAsync();
        var own = await SeedLayoutAsync(ownOrchardId, sharedVarietyId, 106.1, 10.1, zoneCode: "ZN-1", rowCode: "ROW-1", positionCode: 1);
        var otherOrchardId = await SeedOrchardAsync();
        await SeedLayoutAsync(otherOrchardId, sharedVarietyId, 106.1, 10.1, zoneCode: "ZN-1", rowCode: "ROW-1", positionCode: 1);

        // "1" matches the zone code, the row code, the position code and the variety code in both orchards.
        var result = await SearchAsync(ownOrchardId, searchTerm: "1");

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones.Select(z => z.Id), Is.EqualTo(new[] { own.ZoneId }));
            Assert.That(result.Rows.Select(r => r.Id), Is.EqualTo(new[] { own.RowId }));
            Assert.That(result.Positions.Select(p => p.Id), Is.EqualTo(new[] { own.PositionId }));
            Assert.That(result.Plants.Select(p => p.Id), Is.EqualTo(new[] { own.PlantId }));
        });
    }

    [Test]
    public async Task SearchAsync_ByZoneIdOfAnotherOrchard_ReturnsEmpty()
    {
        var varietyId = await SeedVarietyAsync();
        var ownOrchardId = await SeedOrchardAsync();
        await SeedLayoutAsync(ownOrchardId, varietyId, 106.1, 10.1);
        var otherOrchardId = await SeedOrchardAsync();
        var other = await SeedLayoutAsync(otherOrchardId, varietyId, 106.1, 10.1);

        var result = await SearchAsync(ownOrchardId, zoneId: other.ZoneId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones, Is.Empty);
            Assert.That(result.Rows, Is.Empty);
            Assert.That(result.Positions, Is.Empty);
            Assert.That(result.Plants, Is.Empty);
            Assert.That(result.TruncatedTypes, Is.Empty);
        });
    }

    [Test]
    public async Task SearchAsync_WhenPlantsExceedLimit_ReturnsLimitAndMarksPlantsTruncated()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        await SeedRowWithPlantedPositionsAsync(orchardId, varietyId, Enumerable.Range(1, 201).ToArray());

        var result = await SearchAsync(orchardId, varietyId: varietyId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Plants, Has.Count.EqualTo(200));
            Assert.That(result.Plants.Select(p => p.PositionCode), Is.EqualTo(Enumerable.Range(1, 200)));
            Assert.That(result.TruncatedTypes, Is.EquivalentTo([OrchardObjectType.Plant]));
        });
    }

    [Test]
    public async Task SearchAsync_ReturnsPositionsInStableCodeOrder()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var rowId = await SeedRowWithPlantedPositionsAsync(orchardId, varietyId, [3, 1, 2]);

        var result = await SearchAsync(orchardId, rowId: rowId, objectTypes: [OrchardObjectType.Position]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Positions.Select(p => p.PositionCode), Is.EqualTo(Enumerable.Range(1, 3)));
            Assert.That(result.TruncatedTypes, Is.Empty);
        });
    }

    [Test]
    public async Task SearchAsync_ReturnsGeometryAsLongitudeLatitude()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);

        var result = await SearchAsync(orchardId, zoneId: layout.ZoneId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones.Single().Polygon.Type, Is.EqualTo("Polygon"));
            Assert.That(result.Zones.Single().Polygon.Coordinates[0][0][0], Is.EqualTo(106.1).Within(0.0001));
            Assert.That(result.Zones.Single().Polygon.Coordinates[0][0][1], Is.EqualTo(10.1).Within(0.0001));
            Assert.That(result.Rows.Single().Line.Type, Is.EqualTo("LineString"));
            Assert.That(result.Rows.Single().ZoneCode, Is.EqualTo("ZN-A"));
            var position = result.Positions.Single();
            Assert.That(position.Location.Type, Is.EqualTo("Point"));
            Assert.That(position.Location.Coordinates[0], Is.EqualTo(106.12).Within(0.0001));
            Assert.That(position.Location.Coordinates[1], Is.EqualTo(10.12).Within(0.0001));
            Assert.That(position.RowCode, Is.EqualTo("ROW-A"));
            Assert.That(position.CurrentPlant?.Id, Is.EqualTo(layout.PlantId));
        });
    }
}
