using HQSCare.Application.Common.Time;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

internal sealed record SeededPlant(Guid OrchardId, Guid PositionId, Guid PlantId, Guid VarietyId, DateOnly PlantingDate);

internal sealed record SeededPosition(Guid OrchardId, Guid PositionId, Guid VarietyId);

internal static class PlantSpatialSeeder
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    public static DateOnly VietnamToday() => TimeProvider.System.GetVietnamToday();

    private static Polygon Square(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1), new Coordinate(x2, y1), new Coordinate(x2, y2),
            new Coordinate(x1, y2), new Coordinate(x1, y1)
        ]);

    public static async Task<SeededPlant> SeedPlantAsync(
        IServiceProvider services,
        Guid ownerId,
        bool orchardInactive = false,
        bool plantAlreadyEnded = false)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = VietnamToday();
        var plantingDate = today.AddDays(-30);

        var orchard = MemberOrchard.Create($"ORC_{suffix}", $"Orchard {suffix}", $"Address {suffix}", ownerId: ownerId);
        orchard.UpdateBoundary(Square(106.0, 10.0, 106.5, 10.5));
        if (orchardInactive)
        {
            orchard.Deactivate("Suspended by cooperative.");
        }

        var fruitType = FruitType.Create($"FT{suffix}", $"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, $"VR{suffix}", "Cam Sanh");
        var zone = Zone.Create(orchard.Id, "ZN-01", "Zone 1", Square(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1",
            _geometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));
        var plant = Plant.Create(position.Id, variety.Id, plantingDate, today).Value;
        if (plantAlreadyEnded)
        {
            plant.EndPlant(PlantLifecycleStatus.Removed, today.AddDays(-5), "Removed earlier.", today);
        }

        db.MemberOrchards.Add(orchard);
        db.FruitTypes.Add(fruitType);
        db.Varieties.Add(variety);
        db.Zones.Add(zone);
        db.PlantingRows.Add(row);
        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        await db.SaveChangesAsync();

        return new SeededPlant(orchard.Id, position.Id, plant.Id, variety.Id, plantingDate);
    }

    public static async Task<Guid> SeedOpenCorrectiveTaskAsync(IServiceProvider services, SeededPlant seeded)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seeded.PlantId);

        var finding = Finding.Create(seeded.OrchardId, today, InspectionScope.Plant, "Leaf spots observed.",
            affectedPlantId: plant.Id, affectedPlant: plant).Value;
        var task = CareTask.CreateCorrective(seeded.OrchardId, finding.Id, "Spray fungicide.",
            CareTaskTargetScope.Plant, today.AddDays(2), finding: finding,
            targetPlantId: plant.Id, targetPlant: plant).Value;

        db.Findings.Add(finding);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        return task.Id;
    }

    public static async Task<IReadOnlyList<Guid>> SeedOpenCorrectiveTasksAsync(IServiceProvider services, SeededPlant seeded, int count)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seeded.PlantId);

        var finding = Finding.Create(seeded.OrchardId, today, InspectionScope.Plant, "Leaf spots observed.",
            affectedPlantId: plant.Id, affectedPlant: plant).Value;
        db.Findings.Add(finding);

        var taskIds = new List<Guid>(count);
        for (var i = 0; i < count; i++)
        {
            var task = CareTask.CreateCorrective(seeded.OrchardId, finding.Id, "Spray fungicide.",
                CareTaskTargetScope.Plant, today.AddDays(1 + i), finding: finding,
                targetPlantId: plant.Id, targetPlant: plant).Value;
            db.CareTasks.Add(task);
            taskIds.Add(task.Id);
        }

        await db.SaveChangesAsync();
        return taskIds;
    }

    public static async Task<SeededPosition> SeedPositionWithoutPlantAsync(IServiceProvider services, Guid ownerId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var orchard = MemberOrchard.Create($"ORC_{suffix}", $"Orchard {suffix}", $"Address {suffix}", ownerId: ownerId);
        orchard.UpdateBoundary(Square(106.0, 10.0, 106.5, 10.5));

        var fruitType = FruitType.Create($"FT{suffix}", $"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, $"VR{suffix}", "Cam Sanh");
        var zone = Zone.Create(orchard.Id, "ZN-01", "Zone 1", Square(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1",
            _geometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));

        db.MemberOrchards.Add(orchard);
        db.FruitTypes.Add(fruitType);
        db.Varieties.Add(variety);
        db.Zones.Add(zone);
        db.PlantingRows.Add(row);
        db.PlantPositions.Add(position);
        await db.SaveChangesAsync();

        return new SeededPosition(orchard.Id, position.Id, variety.Id);
    }

    public static async Task<Guid> SeedVarietyAsync(IServiceProvider services, bool retired = false)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var fruitType = FruitType.Create($"FT{suffix}", $"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, $"VR{suffix}", "Cam Sanh");
        if (retired)
        {
            var retireResult = variety.Retire();
            Assert.That(retireResult.IsSuccess, Is.True);
        }

        db.FruitTypes.Add(fruitType);
        db.Varieties.Add(variety);
        await db.SaveChangesAsync();

        return variety.Id;
    }
}
