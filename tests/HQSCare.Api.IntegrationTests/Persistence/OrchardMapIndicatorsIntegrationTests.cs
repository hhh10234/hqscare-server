using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class OrchardMapIndicatorsIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static readonly OrchardMapLayer[] _allLayers =
    [
        OrchardMapLayer.Boundary,
        OrchardMapLayer.Zones,
        OrchardMapLayer.Rows,
        OrchardMapLayer.Positions
    ];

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
        _geometryFactory.CreateLineString([new Coordinate(x1, y1), new Coordinate(x2, y2)]);

    private static Point CreatePoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private async Task<Guid> SeedOwnerAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        return await TestAuthHelpers.SeedUserAsync(
            _factory, $"ind_owner_{unique}", $"ind_owner_{unique}@hqscare.com", "StrongPassword123!");
    }

    private async Task<Guid> SeedOrchardAsync(Guid ownerId, Polygon? boundary)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"IND-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Indicator Orchard", "Indicator Address", ownerId: ownerId);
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

    private sealed record SeededIndicatorLayout(
        Guid OrchardId,
        Guid ZoneId,
        Guid RowId,
        Guid Position1Id,
        Guid Plant1Id,
        Guid Position2Id,
        Guid Plant2Id);

    private async Task<SeededIndicatorLayout> SeedLayoutAsync(Guid orchardId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = PlantSpatialSeeder.VietnamToday();

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, "Phuc Trach Pomelo");
        var zoneLegacyCode = ($"ZN-{suffix}").Trim().ToUpperInvariant();
        var zone = Zone.Create(orchardId, "Zone 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var rowLegacyCode = ($"ROW-{suffix}").Trim().ToUpperInvariant();
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateLineString(106.12, 10.12, 106.28, 10.28));
        var pos1 = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        var pos2 = PlantPosition.Create(row.Id, 2, CreatePoint(106.20, 10.20));

        var plant1Result = Plant.Create(pos1.Id, variety.Id, today.AddDays(-30), today);
        Assert.That(plant1Result.IsSuccess, Is.True);
        var plant2Result = Plant.Create(pos2.Id, variety.Id, today.AddDays(-30), today);
        Assert.That(plant2Result.IsSuccess, Is.True);

        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{suffix}");
        db.Varieties.Add(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{suffix}");
        db.Zones.Add(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
        db.PlantPositions.Add(pos1);
        db.PlantPositions.Add(pos2);
        db.Plants.Add(plant1Result.Value);
        db.Plants.Add(plant2Result.Value);

        await db.SaveChangesAsync();
        return new SeededIndicatorLayout(orchardId, zone.Id, row.Id, pos1.Id, plant1Result.Value.Id, pos2.Id, plant2Result.Value.Id);
    }

    private async Task<OrchardMapLayersDto> GetMapLayersAsync(Guid orchardId)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IOrchardMapQueries>();
        return await queries.GetMapLayersAsync(orchardId, _allLayers, null, PlantSpatialSeeder.VietnamToday());
    }

    [Test]
    public async Task Zone_WhenTaskDueToday_CountsCareAttention()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Leaf spots.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Spray fungicide.", CareTaskTargetScope.Zone, today, finding: finding, targetZoneId: zone.Id, targetZone: zone).Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(1));
    }

    [Test]
    public async Task Zone_WhenTaskOverdue_CountsCareAttention()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Leaf spots.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Spray fungicide.", CareTaskTargetScope.Zone, today.AddDays(-3), finding: finding, targetZoneId: zone.Id, targetZone: zone).Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(1));
    }

    [Test]
    public async Task Zone_WhenTaskInFuture_DoesNotCountCareAttention()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Leaf spots.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Spray fungicide.", CareTaskTargetScope.Zone, today.AddDays(1), finding: finding, targetZoneId: zone.Id, targetZone: zone).Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(0));
    }

    [Test]
    public async Task Zone_WhenTaskInProgress_CountsCareAttention()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Leaf spots.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Spray fungicide.", CareTaskTargetScope.Zone, today, finding: finding, targetZoneId: zone.Id, targetZone: zone).Value;
            var startResult = task.Start(TimeProvider.System.GetUtcNow());
            Assert.That(startResult.IsSuccess, Is.True);

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(1));
    }

    [Test]
    public async Task Zone_WhenTaskCompleted_DoesNotCountCareAttention()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Leaf spots.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Spray fungicide.", CareTaskTargetScope.Zone, today, finding: finding, targetZoneId: zone.Id, targetZone: zone).Value;
            var startResult = task.Start(TimeProvider.System.GetUtcNow());
            Assert.That(startResult.IsSuccess, Is.True);
            var completeResult = task.ReportCompletion(TimeProvider.System.GetUtcNow(), [Guid.NewGuid()]);
            Assert.That(completeResult.IsSuccess, Is.True);

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(0));
    }

    [Test]
    public async Task Zone_WhenTaskCancelled_DoesNotCountCareAttention()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Leaf spots.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Spray fungicide.", CareTaskTargetScope.Zone, today, finding: finding, targetZoneId: zone.Id, targetZone: zone).Value;
            var cancelResult = task.Cancel("Weather delay.", TimeProvider.System.GetUtcNow());
            Assert.That(cancelResult.IsSuccess, Is.True);

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(0));
    }

    [Test]
    public async Task Row_WhenRowLevelTaskDue_CountsOnRowOnly()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await db.PlantingRows.Include(r => r.Zone).SingleAsync(r => r.Id == layout.RowId);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Leaf spots.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Prune row.", CareTaskTargetScope.Row, today, finding: finding, targetRowId: row.Id, targetRow: row, targetRowZone: row.Zone).Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var rowDto = result.Rows.Single(r => r.Id == layout.RowId);
        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        var pos1 = result.Positions.Single(p => p.Id == layout.Position1Id);
        var pos2 = result.Positions.Single(p => p.Id == layout.Position2Id);

        Assert.Multiple(() =>
        {
            Assert.That(rowDto.CareAttentionCount, Is.EqualTo(1));
            Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(0), "Row tasks must not bubble up to zone.");
            Assert.That(pos1.CareAttentionCount, Is.EqualTo(0));
            Assert.That(pos2.CareAttentionCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Position_WhenPlantLevelTaskDue_CountsOnPosition()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant1Id);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Pest on tree.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Treat tree 1.", CareTaskTargetScope.Plant, today, finding: finding, targetPlantId: plant1.Id, targetPlant: plant1).Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var pos1 = result.Positions.Single(p => p.Id == layout.Position1Id);
        var pos2 = result.Positions.Single(p => p.Id == layout.Position2Id);
        var rowDto = result.Rows.Single(r => r.Id == layout.RowId);

        Assert.Multiple(() =>
        {
            Assert.That(pos1.CareAttentionCount, Is.EqualTo(1));
            Assert.That(pos2.CareAttentionCount, Is.EqualTo(0));
            Assert.That(rowDto.CareAttentionCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Position_WhenSpecificPlantsTaskDue_CountsOnEachTargetedPosition()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var plant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant1Id);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Shared finding.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(
                orchardId, finding.Id, "Treat both trees.", CareTaskTargetScope.SpecificPlants, today,
                targetZoneId: zone.Id, targetZone: zone, finding: finding, specificPlants: [plant1, plant2]).Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var pos1 = result.Positions.Single(p => p.Id == layout.Position1Id);
        var pos2 = result.Positions.Single(p => p.Id == layout.Position2Id);

        Assert.Multiple(() =>
        {
            Assert.That(pos1.CareAttentionCount, Is.EqualTo(1));
            Assert.That(pos2.CareAttentionCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Position_WhenTaskTargetsEndedPlant_DoesNotCount()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant1Id);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant2Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Disease on plant 1.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var task = CareTask.CreateCorrective(orchardId, finding.Id, "Fungicide.", CareTaskTargetScope.Plant, today, finding: finding, targetPlantId: plant1.Id, targetPlant: plant1).Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant1 = await db.Plants.SingleAsync(p => p.Id == layout.Plant1Id);
            var endResult = plant1.EndPlant(PlantLifecycleStatus.Dead, today, "Plant died.", today);
            Assert.That(endResult.IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var pos1 = result.Positions.Single(p => p.Id == layout.Position1Id);

        Assert.Multiple(() =>
        {
            Assert.That(pos1.CareAttentionCount, Is.EqualTo(0));
            Assert.That(pos1.CurrentPlant, Is.Null);
        });
    }

    [Test]
    public async Task Zone_WhenFindingUnresolved_CountsUnresolvedFinding()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);

            var finding1 = Finding.Create(orchardId, today, InspectionScope.Zone, "Zone issue 1.", affectedZoneId: zone.Id, affectedZone: zone).Value;
            var finding2 = Finding.Create(orchardId, today, InspectionScope.Zone, "Zone issue 2.", affectedZoneId: zone.Id, affectedZone: zone).Value;
            var underTreatmentResult = finding2.MarkUnderTreatment();
            Assert.That(underTreatmentResult.IsSuccess, Is.True);

            await db.Findings.AddRangeAsync(finding1, finding2);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.UnresolvedFindingCount, Is.EqualTo(2));
    }

    [Test]
    public async Task Zone_WhenFindingResolved_DoesNotCount()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);

            var finding = Finding.Create(orchardId, today, InspectionScope.Zone, "Zone issue.", affectedZoneId: zone.Id, affectedZone: zone).Value;
            var resolveResult = finding.Resolve(today);
            Assert.That(resolveResult.IsSuccess, Is.True);

            db.Findings.Add(finding);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        Assert.That(zoneDto.UnresolvedFindingCount, Is.EqualTo(0));
    }

    [Test]
    public async Task Row_WhenRowFindingUnresolved_CountsOnRowOnly()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await db.PlantingRows.Include(r => r.Zone).SingleAsync(r => r.Id == layout.RowId);

            var finding = Finding.Create(orchardId, today, InspectionScope.Row, "Row issue.", affectedRowId: row.Id, affectedRow: row, affectedRowZone: row.Zone).Value;

            db.Findings.Add(finding);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var rowDto = result.Rows.Single(r => r.Id == layout.RowId);
        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);

        Assert.Multiple(() =>
        {
            Assert.That(rowDto.UnresolvedFindingCount, Is.EqualTo(1));
            Assert.That(zoneDto.UnresolvedFindingCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Position_WhenPlantFindingUnresolved_CountsOnPosition()
    {
        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant1Id);

            var finding = Finding.Create(orchardId, today, InspectionScope.Plant, "Plant 1 pest.", affectedPlantId: plant1.Id, affectedPlant: plant1).Value;

            db.Findings.Add(finding);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);

        var pos1 = result.Positions.Single(p => p.Id == layout.Position1Id);
        var pos2 = result.Positions.Single(p => p.Id == layout.Position2Id);

        Assert.Multiple(() =>
        {
            Assert.That(pos1.UnresolvedFindingCount, Is.EqualTo(1));
            Assert.That(pos2.UnresolvedFindingCount, Is.EqualTo(0));
        });
    }
}
