using System.Data.Common;
using System.Data.SqlTypes;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.OrchardMap.Common;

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
        var orchard = MemberOrchard.Create($"Search Orchard {unique}", "Search Address", ownerId: ownerId);
        var boundaryResult = orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
        Assert.That(boundaryResult.IsSuccess, Is.True, "Test boundary must be valid.");

        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"SRC-{unique}");
#endif
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task<Guid> SeedVarietyAsync((string Name, string LegacyCode)? catalogEntry = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, catalogEntry?.Name ?? "Phuc Trach Pomelo");

        db.FruitTypes.Add(fruitType);
        db.Varieties.Add(variety);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid().ToString("N")[..8]}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(catalogEntry?.LegacyCode ?? "VR-PT");
#endif
        await db.SaveChangesAsync();
        return variety.Id;
    }

    private async Task<SeededLayout> SeedLayoutAsync(
        Guid orchardId,
        Guid varietyId,
        double x,
        double y,
        (string Name, string LegacyCode)? zoneEntry = null,
        (string Name, string LegacyCode)? rowEntry = null,
        int positionCode = 1,
        PlantLifecycleStatus? endedStatus = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var zone = Zone.Create(orchardId, zoneEntry?.Name ?? "North Zone", CreatePolygon(x, y, x + 0.05, y + 0.05));
        var row = PlantingRow.Create(zone.Id, rowEntry?.Name ?? "First Row", CreateLineString(x + 0.01, y + 0.01, x + 0.04, y + 0.04));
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
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = LegacyCatalogCode.Normalize(zoneEntry?.LegacyCode ?? "ZN-A");
        db.Entry(row).Property<string>("RowCode").CurrentValue = LegacyCatalogCode.Normalize(rowEntry?.LegacyCode ?? "ROW-A");
#endif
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

        var zone = Zone.Create(orchardId, "Big Zone", CreatePolygon(106.1, 10.1, 106.9, 10.9));
        var row = PlantingRow.Create(zone.Id, "Long Row", CreateLineString(106.11, 10.11, 106.89, 10.11));
        db.Zones.Add(zone);
        db.PlantingRows.Add(row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-BIG";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-BIG";
#endif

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

    private async Task<MapSearchItemsResponse> SearchAsync(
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
    public async Task SearchAsync_BySearchTerm_MatchesZoneAndRowNamesCaseInsensitivelyButNotTheirLegacyCodes()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1,
            zoneEntry: ("Cedar Zone", "ZN-K7"), rowEntry: ("Cedar Row", "ROW-K7"));

        var result = await SearchAsync(orchardId, searchTerm: "cedar");
        // On legacy this token occurs in persisted codes only; on Drop it is absent from all searchable fields.
        var unmatched = await SearchAsync(orchardId, searchTerm: "k7");
        Assert.Multiple(() =>
        {
            Assert.That(unmatched.Zones, Is.Empty);
            Assert.That(unmatched.Rows, Is.Empty);
            Assert.That(unmatched.Positions, Is.Empty);
            Assert.That(unmatched.Plants, Is.Empty);
        });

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
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, rowEntry: ("South Row", "ROW-A"));

        var result = await SearchAsync(orchardId, searchTerm: "south row");

        Assert.Multiple(() =>
        {
            Assert.That(result.Rows.Select(r => r.Id), Is.EqualTo(new[] { layout.RowId }));
            Assert.That(result.Zones, Is.Empty, "The zone of the row does not contain the search term.");
            Assert.That(result.Positions, Is.Empty, "Positions of the row must not match the row name.");
            Assert.That(result.Plants, Is.Empty, "Plants of the row must not match the row name.");
        });
    }

    [Test]
    public async Task SearchAsync_BySearchTermWithoutDiacritics_MatchesVarietyNameWithDiacritics()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync((_vietnameseVarietyName, "VR-BD"));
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
        var varietyId = await SeedVarietyAsync((_vietnameseVarietyName, "VR-BD"));
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);

        var result = await SearchAsync(orchardId, searchTerm: "b\u01B0\u1EDFi");

        Assert.That(result.Plants.Select(p => p.Id), Is.EqualTo(new[] { layout.PlantId }));
    }

    [Test]
    public async Task SearchAsync_ByNumericSearchTerm_MatchesPositionCode()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var matching = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, positionCode: 7);
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneEntry: ("South Zone", "ZN-B"), positionCode: 8);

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
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);

        var result = await SearchAsync(orchardId, searchTerm: "north zone");

        Assert.Multiple(() =>
        {
            Assert.That(result.Zones.Select(z => z.Id), Is.EqualTo(new[] { layout.ZoneId }));
            Assert.That(result.Positions, Is.Empty);
            Assert.That(result.Plants, Is.Empty);
        });
    }

    [Test]
    public async Task SearchAsync_BySearchTermWithLikeWildcard_TreatsWildcardLiterally()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, zoneEntry: ("Zone-A", "ZN-A"));

        var percent = await SearchAsync(orchardId, searchTerm: "%");
        var underscore = await SearchAsync(orchardId, searchTerm: "Zone_A");
        var bracket = await SearchAsync(orchardId, searchTerm: "Zone-[AB]");

        Assert.Multiple(() =>
        {
            Assert.That(percent.Zones, Is.Empty, "'%' must not match every zone.");
            Assert.That(percent.Rows, Is.Empty);
            Assert.That(percent.Plants, Is.Empty);
            Assert.That(underscore.Zones, Is.Empty, "'_' must not match the '-' in Zone-A.");
            Assert.That(bracket.Zones, Is.Empty, "A bracket expression must not match the A in Zone-A.");
        });
    }

    [Test]
    public async Task SearchAsync_ByZoneId_ReturnsZoneWithItsRowsPositionsAndPlants()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var target = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneEntry: ("South Zone", "ZN-B"));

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
        var target = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneEntry: ("South Zone", "ZN-B"));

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
        var varietyA = await SeedVarietyAsync(("Variety A", "VR-A"));
        var varietyB = await SeedVarietyAsync(("Variety B", "VR-B"));
        var activeA = await SeedLayoutAsync(orchardId, varietyA, 106.1, 10.1);
        await SeedLayoutAsync(orchardId, varietyA, 106.3, 10.3, zoneEntry: ("South Zone", "ZN-B"), endedStatus: PlantLifecycleStatus.Dead);
        await SeedLayoutAsync(orchardId, varietyB, 106.5, 10.5, zoneEntry: ("East Zone", "ZN-C"));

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
        var removed = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1, endedStatus: PlantLifecycleStatus.Removed);
        await SeedLayoutAsync(orchardId, varietyId, 106.3, 10.3, zoneEntry: ("South Zone", "ZN-B"));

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
        var sharedVarietyId = await SeedVarietyAsync(("Shared Variety 1", "VR-1"));
        var ownOrchardId = await SeedOrchardAsync();
        var own = await SeedLayoutAsync(ownOrchardId, sharedVarietyId, 106.1, 10.1,
            zoneEntry: ("Zone 1", "ZN-1"), rowEntry: ("Row 1", "ROW-1"));
        var otherOrchardId = await SeedOrchardAsync();
        await SeedLayoutAsync(otherOrchardId, sharedVarietyId, 106.1, 10.1,
            zoneEntry: ("Zone 1", "ZN-1"), rowEntry: ("Row 1", "ROW-1"));

        // Both orchards have matching names and position numbers, so only orchard scoping distinguishes them.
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

    [TestCase("zone", false)]
    [TestCase("row", false)]
    [TestCase("variety", false)]
    [TestCase("zone", true)]
    [TestCase("row", true)]
    [TestCase("variety", true)]
    public async Task SearchAsync_WithForeignOrMissingFilter_ReturnsAllGroupsEmpty(string filter, bool missing)
    {
        var ownOrchardId = await SeedOrchardAsync();
        var ownVarietyId = await SeedVarietyAsync();
        await SeedLayoutAsync(ownOrchardId, ownVarietyId, 106.1, 10.1);
        var otherOrchardId = await SeedOrchardAsync();
        var otherVarietyId = await SeedVarietyAsync();
        var other = await SeedLayoutAsync(otherOrchardId, otherVarietyId, 106.1, 10.1);
        var filterId = missing ? Guid.NewGuid() : filter switch
        {
            "zone" => other.ZoneId,
            "row" => other.RowId,
            "variety" => otherVarietyId,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };

        var result = await SearchAsync(ownOrchardId,
            zoneId: filter == "zone" ? filterId : null,
            rowId: filter == "row" ? filterId : null,
            varietyId: filter == "variety" ? filterId : null);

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
    public async Task SearchAsync_WithPlantHistoryAtOnePosition_OrdersActiveThenPlantingDateThenSqlId()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var layout = await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);
        var today = PlantSpatialSeeder.VietnamToday();
        var historicalIds = new List<Guid>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            foreach (var age in new[] { 10, 20, 10 })
            {
                var result = Plant.CreateHistorical(layout.PositionId, varietyId, today.AddDays(-age),
                    PlantLifecycleStatus.Removed, today.AddDays(-1), today, "Historical tree.");
                Assert.That(result.IsSuccess, Is.True);
                db.Plants.Add(result.Value);
                historicalIds.Add(result.Value.Id);
            }

            await db.SaveChangesAsync();
        }

        var expectedIds = new[] { layout.PlantId }
            .Concat(new[] { historicalIds[0], historicalIds[2] }.OrderBy(id => new SqlGuid(id)))
            .Append(historicalIds[1]);
        var resultItems = await SearchAsync(orchardId, rowId: layout.RowId, objectTypes: [OrchardObjectType.Plant]);

        Assert.Multiple(() =>
        {
            Assert.That(resultItems.Plants.Select(p => p.Id), Is.EqualTo(expectedIds));
            Assert.That(resultItems.Plants.Select(p => p.PlantingDate),
                Is.EqualTo(new[] { today.AddDays(-30), today.AddDays(-10), today.AddDays(-10), today.AddDays(-20) }));
            Assert.That(resultItems.Plants.Select(p => p.PositionId), Is.All.EqualTo(layout.PositionId));
            Assert.That(resultItems.TruncatedTypes, Is.Empty);
        });
    }

    [TestCase(OrchardObjectType.Zone, 200)]
    [TestCase(OrchardObjectType.Zone, 201)]
    [TestCase(OrchardObjectType.Row, 200)]
    [TestCase(OrchardObjectType.Row, 201)]
    [TestCase(OrchardObjectType.Position, 200)]
    [TestCase(OrchardObjectType.Position, 201)]
    [TestCase(OrchardObjectType.Plant, 200)]
    [TestCase(OrchardObjectType.Plant, 201)]
    public async Task SearchAsync_AtEachTypeBoundary_ReturnsExactOrderedIdsAndTruncation(OrchardObjectType objectType, int count)
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        var expectedIds = new Guid[count];
        Guid zoneId;
        Guid rowId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(orchardId, "Boundary Zone", CreatePolygon(106.1, 10.1, 106.9, 10.9));
            var row = PlantingRow.Create(zone.Id, "Boundary Row", CreateLineString(106.11, 10.11, 106.89, 10.11));
            zoneId = zone.Id;
            rowId = row.Id;
            if (objectType != OrchardObjectType.Zone)
            {
                db.Zones.Add(zone);
#if !NAME_KEY_DROP
                db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-BOUNDARY";
#endif
            }

            if (objectType is OrchardObjectType.Position or OrchardObjectType.Plant)
            {
                db.PlantingRows.Add(row);
#if !NAME_KEY_DROP
                db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-BOUNDARY";
#endif
            }

            var today = PlantSpatialSeeder.VietnamToday();
            // Reverse insertion distinguishes the expected name or position order from insertion order.
            for (var index = count - 1; index >= 0; index--)
            {
                var suffix = index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
                if (objectType == OrchardObjectType.Zone)
                {
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
                    var zoneName = $"Boundary Zone {suffix}";
#else
                    const string zoneName = "Boundary Zone";
#endif
                    var item = Zone.Create(orchardId, zoneName, CreatePolygon(106.1, 10.1, 106.2, 10.2));
                    db.Zones.Add(item);
#if !NAME_KEY_DROP
                    db.Entry(item).Property<string>("ZoneCode").CurrentValue = $"ZN-BOUNDARY-{suffix}";
#endif
                    expectedIds[index] = item.Id;
                }
                else if (objectType == OrchardObjectType.Row)
                {
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
                    var rowName = $"Boundary Row {suffix}";
#else
                    const string rowName = "Boundary Row";
#endif
                    var item = PlantingRow.Create(zone.Id, rowName, CreateLineString(106.11, 10.11, 106.19, 10.19));
                    db.PlantingRows.Add(item);
#if !NAME_KEY_DROP
                    db.Entry(item).Property<string>("RowCode").CurrentValue = $"ROW-{suffix}";
#endif
                    expectedIds[index] = item.Id;
                }
                else
                {
                    var position = PlantPosition.Create(row.Id, index + 1, CreatePoint(106.11 + index * 0.0005, 10.11));
                    db.PlantPositions.Add(position);
                    expectedIds[index] = position.Id;
                    if (objectType == OrchardObjectType.Plant)
                    {
                        var plant = Plant.Create(position.Id, varietyId, today.AddDays(-30), today);
                        Assert.That(plant.IsSuccess, Is.True);
                        db.Plants.Add(plant.Value);
                        expectedIds[index] = plant.Value.Id;
                    }
                }
            }

            await db.SaveChangesAsync();
        }

        var result = await SearchAsync(orchardId,
            searchTerm: objectType == OrchardObjectType.Zone ? "BOUNDARY" : null,
            zoneId: objectType == OrchardObjectType.Row ? zoneId : null,
            rowId: objectType == OrchardObjectType.Position ? rowId : null,
            varietyId: objectType == OrchardObjectType.Plant ? varietyId : null,
            objectTypes: [objectType]);
        var actualIds = objectType switch
        {
            OrchardObjectType.Zone => result.Zones.Select(item => item.Id),
            OrchardObjectType.Row => result.Rows.Select(item => item.Id),
            OrchardObjectType.Position => result.Positions.Select(item => item.Id),
            OrchardObjectType.Plant => result.Plants.Select(item => item.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(objectType))
        };
        IEnumerable<Guid> orderedIds = expectedIds;
#if !NAME_KEY_DROP && !NAME_KEY_ENFORCE
        if (objectType is OrchardObjectType.Zone or OrchardObjectType.Row)
        {
            // Legacy rows share the same display name; SQL Server's GUID order breaks the tie.
            orderedIds = expectedIds.OrderBy(id => new SqlGuid(id));
        }
#endif
        Assert.Multiple(() =>
        {
            Assert.That(actualIds, Is.EqualTo(orderedIds.Take(200)));
            Assert.That(result.TruncatedTypes, Is.EqualTo(count == 201 ? new[] { objectType } : []));
            Assert.That(result.Zones.Count + result.Rows.Count + result.Positions.Count + result.Plants.Count, Is.EqualTo(200));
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
            Assert.That(result.Rows.Single().ZoneId, Is.EqualTo(layout.ZoneId));
            Assert.That(result.Rows.Single().ZoneName, Is.EqualTo("North Zone"));
            var position = result.Positions.Single();
            Assert.That(position.Location.Type, Is.EqualTo("Point"));
            Assert.That(position.Location.Coordinates[0], Is.EqualTo(106.12).Within(0.0001));
            Assert.That(position.Location.Coordinates[1], Is.EqualTo(10.12).Within(0.0001));
            Assert.That(position.RowId, Is.EqualTo(layout.RowId));
            Assert.That(position.RowName, Is.EqualTo("First Row"));
            Assert.That(position.CurrentPlant?.Id, Is.EqualTo(layout.PlantId));
        });
    }

    [Test]
    public async Task SearchAsync_SqlShapeAndQueryCount_VerifiesTake201AndNoSelectStarAndSkipsUnneededQueries()
    {
        var orchardId = await SeedOrchardAsync();
        var varietyId = await SeedVarietyAsync();
        await SeedLayoutAsync(orchardId, varietyId, 106.1, 10.1);

        var observer = new SqlQueryObserver();
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(observer);
            }));

        using (var scope = factory.Services.CreateScope())
        {
            var queries = scope.ServiceProvider.GetRequiredService<IOrchardMapQueries>();

            // Query 1: Search all 4 types without plant-only criteria -> exactly 4 queries
            var criteriaAll = new OrchardSearchCriteria(
                SearchTerm: null,
                ZoneId: null,
                RowId: null,
                VarietyId: null,
                LifecycleStatuses: [],
                ObjectTypes: _allTypes);
            observer.Reset();
            await queries.SearchAsync(orchardId, criteriaAll);

            Assert.Multiple(() =>
            {
                Assert.That(observer.Commands, Has.Count.EqualTo(4), "Searching all 4 types must execute exactly 4 queries.");
                foreach (var cmd in observer.Commands)
                {
                    Assert.That(cmd, Does.Contain("TOP("), "Search queries must push TOP() before materialization.");
                    Assert.That(cmd, Does.Not.Contain("SELECT *"), "Search queries must project explicit columns, never SELECT *.");
                    Assert.That(cmd, Does.Contain("MemberOrchardId"), "Search queries must enforce MemberOrchardId predicate.");
                }
                Assert.That(observer.TopBounds, Has.Count.EqualTo(4), "All 4 search queries must push TOP() with parameter bound.");
                Assert.That(observer.TopBounds, Is.All.EqualTo(201), "Search queries must push TOP(201) limit before materialization.");
            });
        }

        using (var scope = factory.Services.CreateScope())
        {
            var queries = scope.ServiceProvider.GetRequiredService<IOrchardMapQueries>();

            // VarietyId limits the text search to plants and their variety names.
            var criteriaPlantOnly = new OrchardSearchCriteria(
                SearchTerm: "pomelo",
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                LifecycleStatuses: [],
                ObjectTypes: _allTypes);
            observer.Reset();
            await queries.SearchAsync(orchardId, criteriaPlantOnly);

            Assert.Multiple(() =>
            {
                Assert.That(observer.Commands, Has.Count.EqualTo(1), "Plant-only criteria must skip zone/row/position queries and execute only 1 query.");
                Assert.That(observer.Commands[0], Does.Contain("TOP("));
                Assert.That(observer.Commands[0], Does.Not.Contain("SELECT *"));
                Assert.That(observer.Commands[0], Does.Contain("MemberOrchardId"));
                Assert.That(observer.TopBounds, Has.Count.EqualTo(1));
                Assert.That(observer.TopBounds[0], Is.EqualTo(201), "Plant-only search query must push TOP(201) limit.");
                // Balance parentheses so nested joins and expressions stay within the candidate subquery.
                var candidateQuery = System.Text.RegularExpressions.Regex.Match(
                    observer.Commands[0],
                    @"\A\s*SELECT\b(?<projection>(?:(?!\bFROM\b).)*)\bFROM\s*\(\s*" +
                    @"(?<candidates>SELECT\s+TOP\s*\([^()]+\)" +
                    @"(?>(?:[^()']+|'(?:[^']|'')*'|(?<depth>\()|(?<-depth>\)))*)(?(depth)(?!)))\)",
                    System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                Assert.That(candidateQuery.Success, Is.True, "Plant search must use a TOP subquery in the outer FROM clause.");
                Assert.That(candidateQuery.Groups["projection"].Value, Does.Contain("[Coordinates]"),
                    "Plant coordinates must be selected outside the TOP subquery.");
                Assert.That(candidateQuery.Groups["candidates"].Value, Does.Not.Contain("[Coordinates]"));
                Assert.That(candidateQuery.Groups["candidates"].Value, Does.Match(@"\bCOLLATE\s+Latin1_General_100_CI_AI\b"));
            });
        }
    }

    private sealed class SqlQueryObserver : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public List<int> TopBounds { get; } = [];

        public void Reset()
        {
            Commands.Clear();
            TopBounds.Clear();
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("PasswordResetDeliveries") &&
                !command.CommandText.Contains("__EFMigrationsHistory") &&
                !command.CommandText.Contains("sp_getapplock") &&
                !command.CommandText.Contains("CooperativeRepresentative"))
            {
                Commands.Add(command.CommandText);

                // Safe extraction of numeric TOP bound without capturing raw parameter values or credentials
                var match = System.Text.RegularExpressions.Regex.Match(
                    command.CommandText,
                    @"TOP\s*\((@\w+)\)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                if (match.Success)
                {
                    var paramPlaceholder = match.Groups[1].Value;
                    foreach (System.Data.Common.DbParameter p in command.Parameters)
                    {
                        if (string.Equals(p.ParameterName, paramPlaceholder, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(p.ParameterName, paramPlaceholder.TrimStart('@'), StringComparison.OrdinalIgnoreCase))
                        {
                            if (p.Value is int intVal)
                            {
                                TopBounds.Add(intVal);
                            }
                            else if (int.TryParse(p.Value?.ToString(), out var parsedInt))
                            {
                                TopBounds.Add(parsedInt);
                            }
                            break;
                        }
                    }
                }
            }
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<object?> ScalarExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("PasswordResetDeliveries") &&
                !command.CommandText.Contains("__EFMigrationsHistory") &&
                !command.CommandText.Contains("sp_getapplock") &&
                !command.CommandText.Contains("CooperativeRepresentative"))
            {
                Commands.Add(command.CommandText);
            }
            return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
}
