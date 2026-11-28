using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class PlantPositionHistoryIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    private static readonly DateOnly _today = new(2026, 10, 20);
    private static readonly DateOnly _day = new(2026, 10, 19);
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

    private static LineString CreateLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([
            new Coordinate(x1, y1), new Coordinate(x2, y2)
        ]);

    private static Point CreatePoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private async Task<(Guid PositionId, Guid VarietyId)> SeedPositionAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"PH-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("History Orchard", "History Address");
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

        var variety = Variety.Create(fruitType.Id, "Phuc Trach Pomelo");
        await db.Varieties.AddAsync(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

        var zoneLegacyCode = "ZN-HIST";
        var zone = Zone.Create(orchard.Id, "History Zone", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

        var rowLegacyCode = "ROW-HIST";
        var row = PlantingRow.Create(zone.Id, "History Row", CreateLineString(106.12, 10.12, 106.28, 10.28));
        await db.PlantingRows.AddAsync(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;

        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        await db.PlantPositions.AddAsync(position);

        await db.SaveChangesAsync();

        return (position.Id, variety.Id);
    }

    private static async Task<Plant> PlantAsync(ApplicationDbContext db, Guid positionId, Guid varietyId, DateOnly plantingDate)
    {
        var plant = Plant.Create(positionId, varietyId, plantingDate, _today).Value;
        db.Plants.Add(plant);
        await db.SaveChangesAsync();
        return plant;
    }

    private static async Task<Plant> ReplaceActiveAsync(ApplicationDbContext db, Plant oldPlant, Guid varietyId, DateOnly replacementDate)
    {
        var result = Plant.ReplacePlant(oldPlant, varietyId, replacementDate, _today, PlantLifecycleStatus.Removed, "Replaced.");
        Assert.That(result.IsSuccess, Is.True);
        var newPlant = result.Value.newPlant;
        db.Plants.Add(newPlant);
        await db.SaveChangesAsync();
        return newPlant;
    }

    private static async Task<Plant> ReplaceEndedAsync(ApplicationDbContext db, Plant oldPlant, Guid varietyId, DateOnly replacementDate)
    {
        var result = Plant.ReplacePlant(oldPlant, varietyId, replacementDate, _today);
        Assert.That(result.IsSuccess, Is.True);
        var newPlant = result.Value.newPlant;
        db.Plants.Add(newPlant);
        await db.SaveChangesAsync();
        return newPlant;
    }

    private static async Task EndAsDeadAsync(ApplicationDbContext db, Plant plant, DateOnly deathDate)
    {
        var result = plant.EndPlant(PlantLifecycleStatus.Dead, deathDate, "Died.", _today);
        Assert.That(result.IsSuccess, Is.True);
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task GetHistoryByPositionIdAsync_WhenReplacedOnSameDay_ReturnsNewPlantFirst()
    {
        var (positionId, varietyId) = await SeedPositionAsync();

        Guid aId, bId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = await PlantAsync(db, positionId, varietyId, _day.AddDays(-30));
            var b = await ReplaceActiveAsync(db, a, varietyId, _day);
            aId = a.Id;
            bId = b.Id;
        }

        using (var readScope = _factory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
            var history = await repo.GetHistoryByPositionIdAsync(positionId);
            Assert.That(history.Select(p => p.Id), Is.EqualTo(new[] { bId, aId }));
        }
    }

    [Test]
    public async Task GetHistoryByPositionIdAsync_WhenReplacementDiesOnSameDay_ReturnsReplacementFirst()
    {
        var (positionId, varietyId) = await SeedPositionAsync();

        Guid aId, bId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = await PlantAsync(db, positionId, varietyId, _day.AddDays(-30));
            var b = await ReplaceActiveAsync(db, a, varietyId, _day);
            await EndAsDeadAsync(db, b, _day);
            aId = a.Id;
            bId = b.Id;
        }

        using (var readScope = _factory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
            var history = await repo.GetHistoryByPositionIdAsync(positionId);
            Assert.That(history.Select(p => p.Id), Is.EqualTo(new[] { bId, aId }));
        }
    }

    [Test]
    public async Task GetHistoryByPositionIdAsync_WhenTwoPlantsFullyTie_ReturnsReplacementFirst()
    {
        var (positionId, varietyId) = await SeedPositionAsync();

        Guid aId, bId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = await PlantAsync(db, positionId, varietyId, _day);
            var b = await ReplaceActiveAsync(db, a, varietyId, _day);
            await EndAsDeadAsync(db, b, _day);
            aId = a.Id;
            bId = b.Id;
        }

        using (var readScope = _factory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
            var history = await repo.GetHistoryByPositionIdAsync(positionId);
            Assert.That(history.Select(p => p.Id), Is.EqualTo(new[] { bId, aId }));
        }
    }

    [Test]
    public async Task GetHistoryByPositionIdAsync_WhenChainOfThreeFullyTies_ReturnsNewestFirst()
    {
        var (positionId, varietyId) = await SeedPositionAsync();

        Guid aId, bId, cId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = await PlantAsync(db, positionId, varietyId, _day);
            var b = await ReplaceActiveAsync(db, a, varietyId, _day);
            await EndAsDeadAsync(db, b, _day);
            var c = await ReplaceEndedAsync(db, b, varietyId, _day);
            aId = a.Id;
            bId = b.Id;
            cId = c.Id;
        }

        using (var readScope = _factory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
            var history = await repo.GetHistoryByPositionIdAsync(positionId);
            Assert.That(history.Select(p => p.Id), Is.EqualTo(new[] { cId, bId, aId }));
        }
    }

    [Test]
    public async Task GetHistoryByPositionIdAsync_WhenChainOfFourFullyTies_ReturnsNewestFirst()
    {
        var (positionId, varietyId) = await SeedPositionAsync();

        Guid aId, bId, cId, dId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = await PlantAsync(db, positionId, varietyId, _day);
            var b = await ReplaceActiveAsync(db, a, varietyId, _day);
            await EndAsDeadAsync(db, b, _day);
            var c = await ReplaceEndedAsync(db, b, varietyId, _day);
            await EndAsDeadAsync(db, c, _day);
            var d = await ReplaceEndedAsync(db, c, varietyId, _day);
            aId = a.Id;
            bId = b.Id;
            cId = c.Id;
            dId = d.Id;
        }

        using (var readScope = _factory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
            var history = await repo.GetHistoryByPositionIdAsync(positionId);
            Assert.That(history.Select(p => p.Id), Is.EqualTo(new[] { dId, cId, bId, aId }));
        }
    }

    [Test]
    public async Task GetLatestByPositionIdAsync_WhenActivePlantExists_ReturnsActivePlant()
    {
        var (positionId, varietyId) = await SeedPositionAsync();

        Guid bId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = await PlantAsync(db, positionId, varietyId, _day.AddDays(-30));
            var b = await ReplaceActiveAsync(db, a, varietyId, _day);
            bId = b.Id;
        }

        using (var readScope = _factory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
            var latest = await repo.GetLatestByPositionIdAsync(positionId);
            Assert.That(latest, Is.Not.Null);
            Assert.That(latest!.Id, Is.EqualTo(bId));
        }
    }

    [Test]
    public async Task GetLatestByPositionIdAsync_WhenAllPlantsEnded_ReturnsMostRecentlyEndedPlant()
    {
        var (positionId, varietyId) = await SeedPositionAsync();

        Guid cId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = await PlantAsync(db, positionId, varietyId, _day);
            var b = await ReplaceActiveAsync(db, a, varietyId, _day);
            await EndAsDeadAsync(db, b, _day);
            var c = await ReplaceEndedAsync(db, b, varietyId, _day);
            await EndAsDeadAsync(db, c, _day);
            cId = c.Id;
        }

        using (var readScope = _factory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
            var latest = await repo.GetLatestByPositionIdAsync(positionId);
            Assert.That(latest, Is.Not.Null);
            Assert.That(latest!.Id, Is.EqualTo(cId));
        }
    }

    [Test]
    public async Task GetLatestByPositionIdAsync_WhenPositionHasNoPlant_ReturnsNull()
    {
        var (positionId, _) = await SeedPositionAsync();

        using var readScope = _factory.Services.CreateScope();
        var repo = readScope.ServiceProvider.GetRequiredService<IPlantRepository>();
        var latest = await repo.GetLatestByPositionIdAsync(positionId);
        Assert.That(latest, Is.Null);
    }
}

