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

        var orchard = MemberOrchard.Create($"Indicator Orchard {ownerId:N}", "Indicator Address", ownerId: ownerId);
        if (boundary is not null)
        {
            var result = orchard.UpdateBoundary(boundary);
            Assert.That(result.IsSuccess, Is.True, "Test boundary must be valid.");
        }

        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"IND-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
#endif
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
        var today = PlantSpatialSeeder.VietnamToday();

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var variety = Variety.Create(fruitType.Id, "Phuc Trach Pomelo");
        var zone = Zone.Create(orchardId, "Zone 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateLineString(106.12, 10.12, 106.28, 10.28));
        var pos1 = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        var pos2 = PlantPosition.Create(row.Id, 2, CreatePoint(106.20, 10.20));

        var plant1Result = Plant.Create(pos1.Id, variety.Id, today.AddDays(-30), today);
        Assert.That(plant1Result.IsSuccess, Is.True);
        var plant2Result = Plant.Create(pos2.Id, variety.Id, today.AddDays(-30), today);
        Assert.That(plant2Result.IsSuccess, Is.True);

        await db.AddRangeAsync(fruitType, variety, zone, row);
#if !NAME_KEY_DROP
        var suffix = Guid.NewGuid().ToString("N")[..8];
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{suffix}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{suffix}");
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN-{suffix}".Trim().ToUpperInvariant();
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"ROW-{suffix}".Trim().ToUpperInvariant();
#endif
        db.PlantPositions.Add(pos1);
        db.PlantPositions.Add(pos2);
        db.Plants.Add(plant1Result.Value);
        db.Plants.Add(plant2Result.Value);

        await db.SaveChangesAsync();
        return new SeededIndicatorLayout(orchardId, zone.Id, row.Id, pos1.Id, plant1Result.Value.Id, pos2.Id, plant2Result.Value.Id);
    }

    private async Task<OrchardMapLayersResponse> GetMapLayersAsync(Guid orchardId)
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

    [Test]
    public async Task Position_WhenAllPositionsEmptyOrOnlyHistoricalPlantsExist_ReturnsZeroIndicators()
    {
        var today = PlantSpatialSeeder.VietnamToday();

        // 1. All positions empty (exercises activePlantIds.Count == 0 short-circuit)
        var emptyOwnerId = await SeedOwnerAsync();
        var emptyOrchardId = await SeedOrchardAsync(emptyOwnerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        Guid emptyPos1Id;
        Guid emptyPos2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = Zone.Create(emptyOrchardId, "Empty Zone", CreatePolygon(106.1, 10.1, 106.3, 10.3));
            var row = PlantingRow.Create(zone.Id, "Empty Row", CreateLineString(106.12, 10.12, 106.28, 10.28));
            var pos1 = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
            var pos2 = PlantPosition.Create(row.Id, 2, CreatePoint(106.20, 10.20));

            await db.AddRangeAsync(zone, row, pos1, pos2);
#if !NAME_KEY_DROP
            var suffix = Guid.NewGuid().ToString("N")[..8];
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN-{suffix}".Trim().ToUpperInvariant();
            db.Entry(row).Property<string>("RowCode").CurrentValue = $"ROW-{suffix}".Trim().ToUpperInvariant();
#endif
            await db.SaveChangesAsync();
            emptyPos1Id = pos1.Id;
            emptyPos2Id = pos2.Id;
        }

        Guid[] expectedEmptyPosIds = [emptyPos1Id, emptyPos2Id];
        var emptyResult = await GetMapLayersAsync(emptyOrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(emptyResult.Positions, Has.Count.EqualTo(2));
            Assert.That(emptyResult.Positions.Select(p => p.Id), Is.EquivalentTo(expectedEmptyPosIds));
            Assert.That(emptyResult.Positions.All(p => p.CurrentPlant is null), Is.True);
            Assert.That(emptyResult.Positions.All(p => p.CareAttentionCount == 0 && p.UnresolvedFindingCount == 0), Is.True);
        });

        // 2. Positions holding only historical Dead / Removed plants with historical tasks and findings
        var histOwnerId = await SeedOwnerAsync();
        var histOrchardId = await SeedOrchardAsync(histOwnerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var histLayout = await SeedLayoutAsync(histOrchardId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == histLayout.ZoneId);
            var plant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == histLayout.Plant1Id);
            var plant2 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == histLayout.Plant2Id);

            var finding1 = Finding.Create(histOrchardId, today, InspectionScope.Plant, "Historical pest 1.", affectedPlantId: plant1.Id, affectedPlant: plant1).Value;
            var finding2 = Finding.Create(histOrchardId, today, InspectionScope.Plant, "Historical pest 2.", affectedPlantId: plant2.Id, affectedPlant: plant2).Value;
            var plantTask = CareTask.CreateCorrective(histOrchardId, finding1.Id, "Plant task.", CareTaskTargetScope.Plant, today, finding: finding1, targetPlantId: plant1.Id, targetPlant: plant1).Value;
            var specificTask = CareTask.CreateCorrective(
                histOrchardId, finding2.Id, "Specific trees task.", CareTaskTargetScope.SpecificPlants, today,
                targetZoneId: zone.Id, targetZone: zone, finding: finding2, specificPlants: [plant1, plant2]).Value;

            await db.Findings.AddRangeAsync(finding1, finding2);
            await db.CareTasks.AddRangeAsync(plantTask, specificTask);
            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant1 = await db.Plants.SingleAsync(p => p.Id == histLayout.Plant1Id);
            var plant2 = await db.Plants.SingleAsync(p => p.Id == histLayout.Plant2Id);
            Assert.That(plant1.EndPlant(PlantLifecycleStatus.Dead, today, "Died.", today).IsSuccess, Is.True);
            Assert.That(plant2.EndPlant(PlantLifecycleStatus.Removed, today, "Removed.", today).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        var histResult = await GetMapLayersAsync(histOrchardId);
        var histPos1 = histResult.Positions.Single(p => p.Id == histLayout.Position1Id);
        var histPos2 = histResult.Positions.Single(p => p.Id == histLayout.Position2Id);

        Assert.Multiple(() =>
        {
            Assert.That(histPos1.CurrentPlant, Is.Null);
            Assert.That(histPos1.CareAttentionCount, Is.EqualTo(0));
            Assert.That(histPos1.UnresolvedFindingCount, Is.EqualTo(0));
            Assert.That(histPos2.CurrentPlant, Is.Null);
            Assert.That(histPos2.CareAttentionCount, Is.EqualTo(0));
            Assert.That(histPos2.UnresolvedFindingCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Position_WhenActivePlantCombinesScopesAndExcludedItems_CountsOnlyEligibleSameOrchardRecords()
    {
        var today = PlantSpatialSeeder.VietnamToday();
        var utcNow = TimeProvider.System.GetUtcNow();

        var ownerId = await SeedOwnerAsync();
        var orchardId = await SeedOrchardAsync(ownerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var layout = await SeedLayoutAsync(orchardId);

        var foreignOwnerId = await SeedOwnerAsync();
        var foreignOrchardId = await SeedOrchardAsync(foreignOwnerId, CreatePolygon(106.0, 10.0, 107.0, 11.0));
        var foreignLayout = await SeedLayoutAsync(foreignOrchardId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == layout.ZoneId);
            var row = await db.PlantingRows.Include(r => r.Zone).SingleAsync(r => r.Id == layout.RowId);
            var plant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == layout.Plant1Id);

            // Eligible unresolved plant findings (2) + excluded resolved plant finding (1)
            var findingOpen = Finding.Create(orchardId, today, InspectionScope.Plant, "Open monitoring pest.", affectedPlantId: plant1.Id, affectedPlant: plant1).Value;
            var findingTreatment = Finding.Create(orchardId, today, InspectionScope.Plant, "Under treatment pest.", affectedPlantId: plant1.Id, affectedPlant: plant1).Value;
            Assert.That(findingTreatment.MarkUnderTreatment().IsSuccess, Is.True);
            var findingResolved = Finding.Create(orchardId, today, InspectionScope.Plant, "Resolved pest.", affectedPlantId: plant1.Id, affectedPlant: plant1).Value;
            Assert.That(findingResolved.Resolve(today).IsSuccess, Is.True);

            // Zone and Row findings/tasks in same orchard must stay isolated from Position counts
            var zoneFinding = Finding.Create(orchardId, today, InspectionScope.Zone, "Zone finding.", affectedZoneId: zone.Id, affectedZone: zone).Value;
            var rowFinding = Finding.Create(orchardId, today, InspectionScope.Row, "Row finding.", affectedRowId: row.Id, affectedRow: row, affectedRowZone: row.Zone).Value;
            var zoneTask = CareTask.CreateCorrective(orchardId, zoneFinding.Id, "Zone spray.", CareTaskTargetScope.Zone, today, finding: zoneFinding, targetZoneId: zone.Id, targetZone: zone).Value;
            var rowTask = CareTask.CreateCorrective(orchardId, rowFinding.Id, "Row prune.", CareTaskTargetScope.Row, today, finding: rowFinding, targetRowId: row.Id, targetRow: row, targetRowZone: row.Zone).Value;

            // Eligible due Plant + overdue SpecificPlants tasks on Plant 1 (total 2)
            var eligiblePlantTask = CareTask.CreateCorrective(orchardId, findingOpen.Id, "Due plant task.", CareTaskTargetScope.Plant, today, finding: findingOpen, targetPlantId: plant1.Id, targetPlant: plant1).Value;
            var eligibleSpecificTask = CareTask.CreateCorrective(
                orchardId, findingTreatment.Id, "Overdue specific task.", CareTaskTargetScope.SpecificPlants, today.AddDays(-1),
                targetZoneId: zone.Id, targetZone: zone, finding: findingTreatment, specificPlants: [plant1]).Value;
            Assert.That(eligibleSpecificTask.Start(utcNow).IsSuccess, Is.True);

            // Excluded tasks on Plant 1 (Completed, Cancelled, Future Scheduled, Future InProgress)
            var completedTask = CareTask.CreateCorrective(orchardId, findingOpen.Id, "Completed task.", CareTaskTargetScope.Plant, today, finding: findingOpen, targetPlantId: plant1.Id, targetPlant: plant1).Value;
            Assert.That(completedTask.Start(utcNow).IsSuccess, Is.True);
            Assert.That(completedTask.ReportCompletion(utcNow, [Guid.NewGuid()]).IsSuccess, Is.True);

            var cancelledTask = CareTask.CreateCorrective(
                orchardId, findingOpen.Id, "Cancelled specific task.", CareTaskTargetScope.SpecificPlants, today,
                targetZoneId: zone.Id, targetZone: zone, finding: findingOpen, specificPlants: [plant1]).Value;
            Assert.That(cancelledTask.Cancel("Cancelled.", utcNow).IsSuccess, Is.True);

            var futurePlantTask = CareTask.CreateCorrective(orchardId, findingOpen.Id, "Future plant task.", CareTaskTargetScope.Plant, today.AddDays(1), finding: findingOpen, targetPlantId: plant1.Id, targetPlant: plant1).Value;
            var futureSpecificTask = CareTask.CreateCorrective(
                orchardId, findingTreatment.Id, "Future in-progress specific task.", CareTaskTargetScope.SpecificPlants, today.AddDays(2),
                targetZoneId: zone.Id, targetZone: zone, finding: findingTreatment, specificPlants: [plant1]).Value;
            Assert.That(futureSpecificTask.Start(utcNow).IsSuccess, Is.True);

            // Foreign orchard records (must never leak into caller orchard counts)
            var foreignZone = await db.Zones.SingleAsync(z => z.Id == foreignLayout.ZoneId);
            var foreignPlant1 = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == foreignLayout.Plant1Id);
            var foreignFinding = Finding.Create(foreignOrchardId, today, InspectionScope.Plant, "Foreign pest.", affectedPlantId: foreignPlant1.Id, affectedPlant: foreignPlant1).Value;
            var foreignPlantTask = CareTask.CreateCorrective(foreignOrchardId, foreignFinding.Id, "Foreign plant task.", CareTaskTargetScope.Plant, today, finding: foreignFinding, targetPlantId: foreignPlant1.Id, targetPlant: foreignPlant1).Value;
            var foreignSpecificTask = CareTask.CreateCorrective(
                foreignOrchardId, foreignFinding.Id, "Foreign specific task.", CareTaskTargetScope.SpecificPlants, today,
                targetZoneId: foreignZone.Id, targetZone: foreignZone, finding: foreignFinding, specificPlants: [foreignPlant1]).Value;

            await db.Findings.AddRangeAsync(findingOpen, findingTreatment, findingResolved, zoneFinding, rowFinding, foreignFinding);
            await db.CareTasks.AddRangeAsync(
                zoneTask, rowTask,
                eligiblePlantTask, eligibleSpecificTask,
                completedTask, cancelledTask, futurePlantTask, futureSpecificTask,
                foreignPlantTask, foreignSpecificTask);
            await db.SaveChangesAsync();
        }

        var result = await GetMapLayersAsync(orchardId);
        var pos1 = result.Positions.Single(p => p.Id == layout.Position1Id);
        var pos2 = result.Positions.Single(p => p.Id == layout.Position2Id);
        var zoneDto = result.Zones.Single(z => z.Id == layout.ZoneId);
        var rowDto = result.Rows.Single(r => r.Id == layout.RowId);

        Assert.Multiple(() =>
        {
            Assert.That(pos1.CareAttentionCount, Is.EqualTo(2));
            Assert.That(pos1.UnresolvedFindingCount, Is.EqualTo(2));
            Assert.That(pos2.CareAttentionCount, Is.EqualTo(0));
            Assert.That(pos2.UnresolvedFindingCount, Is.EqualTo(0));
            Assert.That(zoneDto.CareAttentionCount, Is.EqualTo(1));
            Assert.That(zoneDto.UnresolvedFindingCount, Is.EqualTo(1));
            Assert.That(rowDto.CareAttentionCount, Is.EqualTo(1));
            Assert.That(rowDto.UnresolvedFindingCount, Is.EqualTo(1));
        });
    }
}
