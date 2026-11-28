using HQSCare.Application.Common.Models;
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

        var orchardLegacyCode = $"ORC_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create($"Orchard {suffix}", $"Address {suffix}", ownerId: ownerId);
        orchard.UpdateBoundary(Square(106.0, 10.0, 106.5, 10.5));
        if (orchardInactive)
        {
            orchard.Deactivate("Suspended by cooperative.");
        }

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, "Cam Sanh");
        var zoneLegacyCode = "ZN-01";
        var zone = Zone.Create(orchard.Id, "Zone 1", Square(106.1, 10.1, 106.3, 10.3));
        var rowLegacyCode = "ROW-01";
        var row = PlantingRow.Create(zone.Id, "Row 1",
            _geometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));
        var plant = Plant.Create(position.Id, variety.Id, plantingDate, today).Value;
        if (plantAlreadyEnded)
        {
            plant.EndPlant(PlantLifecycleStatus.Removed, today.AddDays(-5), "Removed earlier.", today);
        }

        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Varieties.Add(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
        db.Zones.Add(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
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

    public static async Task<IReadOnlyList<Guid>> SeedOpenCorrectiveTasksAsync(IServiceProvider services, SeededPlant seeded, int count, bool sameExecutionDate = false)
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
                CareTaskTargetScope.Plant, today.AddDays(sameExecutionDate ? 1 : 1 + i), finding: finding,
                targetPlantId: plant.Id, targetPlant: plant).Value;
            db.CareTasks.Add(task);
            taskIds.Add(task.Id);
        }

        await db.SaveChangesAsync();
        return taskIds;
    }

    // A routine task needs the active crop season of the plant's zone and variety, and only one may be active, so all routine
    // tasks of a seeded plant are created in a single call.
    public static async Task<IReadOnlyList<Guid>> SeedRoutineCareTasksAsync(
        IServiceProvider services,
        SeededPlant seeded,
        params (CareTaskTargetScope Scope, DateOnly ExecutionDate)[] tasks)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = VietnamToday();

        var plant = await LoadPlantWithLocationAsync(db, seeded.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var zone = row.Zone!;

        var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
        var season = CropSeason.Create(zone.Id, seeded.VarietyId, lifecycleStage.Id, lifecycle.Id, seasonalStage.Id,
            "Season 2026", today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(seasonalStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
        db.VarietyLifecycles.Add(lifecycle);
        db.CropSeasons.Add(season);

        var taskIds = new List<Guid>(tasks.Length);
        foreach (var (targetScope, executionDate) in tasks)
        {
            var result = targetScope switch
            {
                CareTaskTargetScope.Plant => CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, targetScope,
                    executionDate, cropSeason: season, cropSeasonStage: stage, targetPlantId: plant.Id, targetPlant: plant),
                CareTaskTargetScope.SpecificPlants => CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, targetScope,
                    executionDate, cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone,
                    specificPlants: [plant]),
                CareTaskTargetScope.Row => CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, targetScope,
                    executionDate, cropSeason: season, cropSeasonStage: stage, targetRowId: row.Id, targetRow: row,
                    targetRowZone: zone),
                CareTaskTargetScope.Zone => CareTask.CreateRoutine(seeded.OrchardId, season.Id, stage.Id, targetScope,
                    executionDate, cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone),
                _ => throw new ArgumentOutOfRangeException(nameof(tasks), targetScope, "Unsupported routine task target."),
            };
            Assert.That(result.IsSuccess, Is.True, $"Seed routine task must be valid: {result.Error.Code}");
            db.CareTasks.Add(result.Value);
            taskIds.Add(result.Value.Id);
        }

        await db.SaveChangesAsync();
        return taskIds;
    }

    public static async Task<Guid> SeedInspectionAsync(
        IServiceProvider services,
        SeededPlant seeded,
        DateOnly inspectionDate,
        InspectionScope inspectionScope = InspectionScope.Plant)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = VietnamToday();

        var plant = await LoadPlantWithLocationAsync(db, seeded.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var result = inspectionScope switch
        {
            InspectionScope.Plant => InspectionResult.Create(seeded.OrchardId, inspectionDate, inspectionScope,
                InspectionOutcome.AbnormalityFound, today, targetPlantId: plant.Id, targetPlant: plant, notes: "Leaves yellowing."),
            InspectionScope.Row => InspectionResult.Create(seeded.OrchardId, inspectionDate, inspectionScope,
                InspectionOutcome.NoAbnormality, today, targetRowId: row.Id, targetRow: row, targetRowZone: row.Zone),
            _ => throw new ArgumentOutOfRangeException(nameof(inspectionScope), inspectionScope, "Unsupported inspection scope."),
        };
        Assert.That(result.IsSuccess, Is.True, $"Seed inspection must be valid: {result.Error.Code}");

        db.InspectionResults.Add(result.Value);
        await db.SaveChangesAsync();
        return result.Value.Id;
    }

    public static async Task<Guid> SeedFindingAsync(
        IServiceProvider services,
        SeededPlant seeded,
        DateOnly recordedDate,
        InspectionScope affectedScope = InspectionScope.Plant)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var plant = await LoadPlantWithLocationAsync(db, seeded.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var result = affectedScope switch
        {
            InspectionScope.Plant => Finding.Create(seeded.OrchardId, recordedDate, affectedScope, "Leaf spots observed.",
                affectedPlantId: plant.Id, affectedPlant: plant),
            InspectionScope.Row => Finding.Create(seeded.OrchardId, recordedDate, affectedScope, "Aphids along the row.",
                affectedRowId: row.Id, affectedRow: row, affectedRowZone: row.Zone),
            _ => throw new ArgumentOutOfRangeException(nameof(affectedScope), affectedScope, "Unsupported finding scope."),
        };
        Assert.That(result.IsSuccess, Is.True, $"Seed finding must be valid: {result.Error.Code}");

        db.Findings.Add(result.Value);
        await db.SaveChangesAsync();
        return result.Value.Id;
    }

    private static Task<Plant> LoadPlantWithLocationAsync(ApplicationDbContext db, Guid plantId) =>
        db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == plantId);

    public static async Task<SeededPosition> SeedPositionWithoutPlantAsync(IServiceProvider services, Guid ownerId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var orchardLegacyCode = $"ORC_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create($"Orchard {suffix}", $"Address {suffix}", ownerId: ownerId);
        orchard.UpdateBoundary(Square(106.0, 10.0, 106.5, 10.5));

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, "Cam Sanh");
        var zoneLegacyCode = "ZN-01";
        var zone = Zone.Create(orchard.Id, "Zone 1", Square(106.1, 10.1, 106.3, 10.3));
        var rowLegacyCode = "ROW-01";
        var row = PlantingRow.Create(zone.Id, "Row 1",
            _geometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));

        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Varieties.Add(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
        db.Zones.Add(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
        db.PlantPositions.Add(position);
        await db.SaveChangesAsync();

        return new SeededPosition(orchard.Id, position.Id, variety.Id);
    }

    public static async Task<Guid> SeedVarietyAsync(IServiceProvider services, bool retired = false)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, "Cam Sanh");
        if (retired)
        {
            var retireResult = variety.Retire();
            Assert.That(retireResult.IsSuccess, Is.True);
        }

        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Varieties.Add(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
        await db.SaveChangesAsync();

        return variety.Id;
    }
}
