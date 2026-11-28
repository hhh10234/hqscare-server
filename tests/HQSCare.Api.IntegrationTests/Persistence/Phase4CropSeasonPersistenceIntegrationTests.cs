using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class Phase4CropSeasonPersistenceIntegrationTests
{
    private sealed class MigrationTestWebApplicationFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
            });
        }
    }

    private MigrationTestWebApplicationFactory _factory = null!;
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 10, 23);

    [SetUp]
    public void SetUp()
    {
        _factory = new MigrationTestWebApplicationFactory();
    }

    private static async Task ResetAndMigrateToAsync(ApplicationDbContext db, string? targetMigration = null)
    {
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(db.Database.GetConnectionString()!);
        await db.Database.ExecuteSqlRawAsync(@"
            DECLARE @sql NVARCHAR(MAX) = N'';
            SELECT @sql += N'ALTER TABLE ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) +
                           N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';' + CHAR(13)
            FROM sys.foreign_keys fk
            JOIN sys.tables t ON fk.parent_object_id = t.object_id
            JOIN sys.schemas s ON t.schema_id = s.schema_id;

            SELECT @sql += N'DROP TABLE ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N';' + CHAR(13)
            FROM sys.tables t
            JOIN sys.schemas s ON t.schema_id = s.schema_id;

            EXEC sp_executesql @sql;");

        var migrator = db.GetService<IMigrator>();
        if (targetMigration != null)
        {
            await migrator.MigrateAsync(targetMigration);
        }
        else
        {
            await migrator.MigrateAsync();
        }
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    private static LineString CreateLineString(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);
    }

    private static Point CreatePoint(double x, double y)
    {
        return _geometryFactory.CreatePoint(new Coordinate(x, y));
    }

    [Test]
    public async Task RoundTrip_VarietyLifecycle_WithHierarchy_ShouldPersistAndReloadCorrectly()
    {
        Guid orchardId;
        Guid varietyId;
        Guid lifecycleId;
        Guid lifecycleStageId;
        Guid seasonalStageId;
        Guid careActionId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Quy Trình Test", "Tiền Giang", 10000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            orchardId = orchard.Id;

            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            await db.FruitTypes.AddAsync(fruitType);
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

            var variety = Variety.Create(fruitType.Id, "Ri6");
            await db.Varieties.AddAsync(variety);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
            varietyId = variety.Id;

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Lít", "L");
            await db.Units.AddAsync(unit);

            var item = InventoryItem.CreateReusableTool(orchardId, "Bình xịt điện", unit.Id).Value;
            await db.InventoryItems.AddAsync(item);

            await db.SaveChangesAsync();

            var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, _today, version: 1).Value;
            var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh", "Hướng dẫn chăm sóc vườn kinh doanh").Value;
            var sStage = lStage.AddSeasonalStage(10, "Ra hoa").Value;
            var action = sStage.AddCareAction(
                "Tưới nước",
                CareActionRecurrence.Recurring,
                cycleIntervalDays: 7,
                milestone: null,
                instructions: "Tưới đều 30L/gốc",
                defaultInventoryItemId: item.Id,
                defaultQuantity: 30m,
                defaultInventoryItem: item).Value;

            await db.VarietyLifecycles.AddAsync(lifecycle);
            await db.SaveChangesAsync();

            lifecycleId = lifecycle.Id;
            lifecycleStageId = lStage.Id;
            seasonalStageId = sStage.Id;
            careActionId = action.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var loadedLifecycle = await db.VarietyLifecycles
                .Include(l => l.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions)
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == lifecycleId);

            Assert.That(loadedLifecycle, Is.Not.Null);
            Assert.That(loadedLifecycle!.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(loadedLifecycle.VarietyId, Is.EqualTo(varietyId));
            Assert.That(loadedLifecycle.Version, Is.EqualTo(1));
            Assert.That(loadedLifecycle.IsCurrent, Is.True);
            Assert.That(loadedLifecycle.Stages, Has.Count.EqualTo(1));

            var loadedLStage = loadedLifecycle.Stages.First();
            Assert.That(loadedLStage.Id, Is.EqualTo(lifecycleStageId));
            Assert.That(loadedLStage.StageOrder, Is.EqualTo(10));
            Assert.That(loadedLStage.SeasonalStages, Has.Count.EqualTo(1));

            var loadedSStage = loadedLStage.SeasonalStages.First();
            Assert.That(loadedSStage.Id, Is.EqualTo(seasonalStageId));
            Assert.That(loadedSStage.StageOrder, Is.EqualTo(10));
            Assert.That(loadedSStage.CareActions, Has.Count.EqualTo(1));

            var loadedAction = loadedSStage.CareActions.First();
            Assert.That(loadedAction.Id, Is.EqualTo(careActionId));
            Assert.That(loadedAction.CareType, Is.EqualTo("Tưới nước"));
            Assert.That(loadedAction.Recurrence, Is.EqualTo(CareActionRecurrence.Recurring));
            Assert.That(loadedAction.CycleIntervalDays, Is.EqualTo(7));
            Assert.That(loadedAction.DefaultQuantity, Is.EqualTo(30m));
        }
    }

    [Test]
    public async Task RoundTrip_CropSeason_WithCarePlanAndStages_ShouldPersistCorrectly()
    {
        Guid cropSeasonId;
        Guid initialSeasonalStageId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Mùa Vụ Test", "Bến Tre", 12000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            await db.FruitTypes.AddAsync(fruitType);
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

            var variety = Variety.Create(fruitType.Id, "Da Xanh");
            await db.Varieties.AddAsync(variety);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchard.Id, "Khu Bưởi 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
            await db.Zones.AddAsync(zone);
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, version: 1).Value;
            var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
            var sStage1 = lStage.AddSeasonalStage(10, "Làm đọt").Value;
            sStage1.AddCareAction("Bón lân", CareActionRecurrence.Recurring, 14, null);
            var oneTimeAction = sStage1.AddCareAction("Tỉa cành vượt", CareActionRecurrence.OneTime, null, "Đầu mùa").Value;

            var sStage2 = lStage.AddSeasonalStage(20, "Xử lý ra hoa").Value;
            sStage2.AddCareAction("Xiết nước", CareActionRecurrence.Recurring, 7, null);

            await db.VarietyLifecycles.AddAsync(lifecycle);
            await db.SaveChangesAsync();

            initialSeasonalStageId = sStage1.Id;

            var season = CropSeason.Create(
                zone.Id,
                variety.Id,
                lStage.Id,
                lifecycle.Id,
                initialSeasonalStageId,
                "Mùa vụ Bưởi Da Xanh 2026-2027",
                _today,
                baselineLifecycle: lifecycle,
                zone: zone).Value;

            var oneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [oneTimeAction.Id] = _today.AddDays(10)
            };

            var planResult = season.ApplyCarePlan(lifecycle, _today, oneTimeDates);
            Assert.That(planResult.IsSuccess, Is.True);

            await db.CropSeasons.AddAsync(season);
            await db.SaveChangesAsync();

            cropSeasonId = season.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var loadedSeason = await db.CropSeasons
                .Include(s => s.CarePlan)
                .Include(s => s.Stages)
                    .ThenInclude(st => st.ExpectedCares)
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == cropSeasonId);

            Assert.That(loadedSeason, Is.Not.Null);
            Assert.That(loadedSeason!.SeasonName, Is.EqualTo("Mùa vụ Bưởi Da Xanh 2026-2027"));
            Assert.That(loadedSeason.InitialSeasonalStageId, Is.EqualTo(initialSeasonalStageId));
            Assert.That(loadedSeason.Status, Is.EqualTo(CropSeasonStatus.Active));

            Assert.That(loadedSeason.CarePlan, Is.Not.Null);
            Assert.That(loadedSeason.CarePlan!.AppliedLifecycleVersion, Is.EqualTo(1));

            Assert.That(loadedSeason.Stages, Has.Count.EqualTo(2));

            var activeStage = loadedSeason.Stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
            Assert.That(activeStage, Is.Not.Null);
            Assert.That(activeStage!.SeasonalStageId, Is.EqualTo(initialSeasonalStageId));
            Assert.That(activeStage.StartDate, Is.EqualTo(_today));
            Assert.That(activeStage.ExpectedCares, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task FilteredUniqueIndex_ActiveCropSeason_EnforcesSingleActiveSeasonPerZoneAndVariety()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vườn Unique Test", "Đồng Tháp", 5000m);
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

        var variety = Variety.Create(fruitType.Id, "Cát Chu");
        await db.Varieties.AddAsync(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

        var zoneLegacyCode = "ZN-U1";
        var zone = Zone.Create(orchard.Id, "Khu Xoài 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        await db.VarietyLifecycles.AddAsync(lifecycle);

        var season1 = CropSeason.Create(zone.Id, variety.Id, lStage.Id, lifecycle.Id, sStage.Id, "Mùa vụ 1", _today, baselineLifecycle: lifecycle, zone: zone).Value;
        var season2 = CropSeason.Create(zone.Id, variety.Id, lStage.Id, lifecycle.Id, sStage.Id, "Mùa vụ 2", _today, baselineLifecycle: lifecycle, zone: zone).Value;

        await db.CropSeasons.AddAsync(season1);
        await db.CropSeasons.AddAsync(season2);

        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        var sqlEx = (SqlException)ex.InnerException!;
        Assert.That(sqlEx.Number, Is.EqualTo(2601).Or.EqualTo(2627));
    }

    [Test]
    public async Task FilteredUniqueIndex_ActiveStage_EnforcesSingleActiveStagePerSeason()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vườn Stage Test", "Vĩnh Long", 5000m);
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

        var variety = Variety.Create(fruitType.Id, "Ruột Đỏ");
        await db.Varieties.AddAsync(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

        var zoneLegacyCode = "ZN-S1";
        var zone = Zone.Create(orchard.Id, "Khu Mít 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Giai đoạn 1").Value;
        var sStage2 = lStage.AddSeasonalStage(20, "Giai đoạn 2").Value;
        await db.VarietyLifecycles.AddAsync(lifecycle);

        var season = CropSeason.Create(zone.Id, variety.Id, lStage.Id, lifecycle.Id, sStage.Id, "Mùa Mít 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;

        var stage1 = season.AddStage(sStage.Id, 10, "Giai đoạn 1", _today.AddDays(30)).Value;
        var stage2 = season.AddStage(sStage2.Id, 20, "Giai đoạn 2", _today.AddDays(60)).Value;

        season.ActivateInitialStage(sStage.Id, _today);

        await db.CropSeasons.AddAsync(season);
        await db.SaveChangesAsync();

        // Attempting to update a second stage to Active in the same season triggers UQ_ActiveStage_Per_Season
        var ex = Assert.ThrowsAsync<SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE [CropSeasonStages] SET [Status] = 'Active', [StartDate] = {0} WHERE [Id] = {1}",
                _today,
                stage2.Id);
        });
        Assert.That(ex!.Number, Is.EqualTo(2601).Or.EqualTo(2627));
    }

    [Test]
    public async Task CheckConstraints_CareAction_And_StageReview_EnforceBusinessRules()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vườn CK Test", "Cần Thơ", 5000m);
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

        var variety = Variety.Create(fruitType.Id, "Nhãn");
        await db.Varieties.AddAsync(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

        var zoneLegacyCode = "ZN-CK1";
        var zone = Zone.Create(orchard.Id, "Khu CK 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        await db.VarietyLifecycles.AddAsync(lifecycle);

        var season = CropSeason.Create(zone.Id, variety.Id, lStage.Id, lifecycle.Id, sStage.Id, "Mùa CK 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage1 = season.AddStage(sStage.Id, 10, "Ra đọt", _today.AddDays(30)).Value;
        season.ActivateInitialStage(sStage.Id, _today);
        await db.CropSeasons.AddAsync(season);

        await db.SaveChangesAsync();

        // 1. Raw SQL insert violating CK_CareActions_RecurrenceRule (Recurring requires CycleIntervalDays > 0)
        var invalidActionSql = @"
            INSERT INTO CareActions (Id, SeasonalStageId, CareType, Recurrence, CycleIntervalDays, Milestone)
            VALUES ({0}, {1}, 'Tưới nước', 'Recurring', NULL, NULL);";

        var exAction = Assert.ThrowsAsync<SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync(invalidActionSql, Guid.NewGuid(), sStage.Id);
        });

        Assert.That(exAction!.Number, Is.EqualTo(547), "SQL Server must return error 547 for CK_CareActions_RecurrenceRule CHECK constraint violation.");

        // 2. Raw SQL insert violating CK_StageReviews_KeepRule (Keep decision requires Reason and NextReviewDate)
        var invalidReviewSql = @"
            INSERT INTO StageReviews (Id, CropSeasonStageId, ReviewDate, FieldObservations, Decision, Reason, NextReviewDate)
            VALUES ({0}, {1}, {2}, 'Cây phát triển tốt', 'Keep', NULL, NULL);";

        var exReview = Assert.ThrowsAsync<SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync(invalidReviewSql, Guid.NewGuid(), stage1.Id, _today);
        });

        Assert.That(exReview!.Number, Is.EqualTo(547), "SQL Server must return error 547 for CK_StageReviews_KeepRule CHECK constraint violation.");
    }

    [Test]
    public async Task OperationalExpense_PersistsWithCropSeasonFK_And_CascadeSetNull()
    {
        Guid expenseId;
        Guid seasonId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Expense Test", "An Giang", 8000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            await db.FruitTypes.AddAsync(fruitType);
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

            var variety = Variety.Create(fruitType.Id, "Xuồng Cơm Vàng");
            await db.Varieties.AddAsync(variety);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

            var zoneLegacyCode = "ZN-E1";
            var zone = Zone.Create(orchard.Id, "Khu Nhãn 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
            await db.Zones.AddAsync(zone);
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, 1).Value;
            var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
            var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
            await db.VarietyLifecycles.AddAsync(lifecycle);

            var season = CropSeason.Create(zone.Id, variety.Id, lStage.Id, lifecycle.Id, sStage.Id, "Mùa Nhãn 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;
            await db.CropSeasons.AddAsync(season);
            seasonId = season.Id;

            var expense = OperationalExpense.Create(
                orchard.Id,
                _today,
                500000m,
                ExpenseCategory.Transport,
                "Chở vật tư mùa vụ",
                relatedCropSeasonId: season.Id,
                relatedCropSeason: season).Value;
            await db.OperationalExpenses.AddAsync(expense);
            expenseId = expense.Id;

            await db.SaveChangesAsync();
        }

        // Execute raw SQL DELETE on CropSeasons while untracked in new scope
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Delete season directly
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [CropSeasons] WHERE [Id] = {0}", seasonId);

            // Verify SET NULL cascade on OperationalExpense
            var reloadedExpense = await db.OperationalExpenses.AsNoTracking().FirstOrDefaultAsync(e => e.Id == expenseId);
            Assert.That(reloadedExpense, Is.Not.Null);
            Assert.That(reloadedExpense!.RelatedCropSeasonId, Is.Null, "Foreign key RelatedCropSeasonId must cascade SET NULL upon season deletion.");
        }
    }

    [Test]
    public async Task RestrictDelete_Variety_And_Zone_WithCropSeason_ShouldFail()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vườn Restrict Test", "Hậu Giang", 6000m);
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

        var variety = Variety.Create(fruitType.Id, "Không Hạt");
        await db.Varieties.AddAsync(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

        var zoneLegacyCode = "ZN-R1";
        var zone = Zone.Create(orchard.Id, "Khu Chanh 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        await db.VarietyLifecycles.AddAsync(lifecycle);

        var season = CropSeason.Create(zone.Id, variety.Id, lStage.Id, lifecycle.Id, sStage.Id, "Mùa Chanh 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;
        await db.CropSeasons.AddAsync(season);
        await db.SaveChangesAsync();

        // Attempt raw SQL DELETE on Varieties
        var exVariety = Assert.ThrowsAsync<SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [Varieties] WHERE [Id] = {0}", variety.Id);
        });
        Assert.That(exVariety!.Number, Is.EqualTo(547), "SQL Server must return error 547 for RESTRICT foreign key constraint on Variety.");

        // Attempt raw SQL DELETE on Zones
        var exZone = Assert.ThrowsAsync<SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [Zones] WHERE [Id] = {0}", zone.Id);
        });
        Assert.That(exZone!.Number, Is.EqualTo(547), "SQL Server must return error 547 for RESTRICT foreign key constraint on Zone.");
    }

    [Test]
    public async Task CheckConstraints_CropSeason_EnforcesBusinessRules()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vườn CK Season Test", "Bến Tre", 5000m);
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

        var variety = Variety.Create(fruitType.Id, "Da Xanh");
        await db.Varieties.AddAsync(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

        var zoneLegacyCode = "ZN-CKS1";
        var zone = Zone.Create(orchard.Id, "Khu CK Season 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        await db.VarietyLifecycles.AddAsync(lifecycle);

        await db.SaveChangesAsync();

        // Raw SQL insert violating CK_CropSeasons_Dates (EndDate < StartDate)
        // All Foreign Keys (ZoneId, VarietyId, CurrentLifecycleStageId, BaselineLifecycleId, InitialSeasonalStageId)
        // and NOT NULL columns (SeasonName, Status = 'Active') are completely valid, isolating the failure to CK_CropSeasons_Dates.
        var invalidSeasonSql = @"
            INSERT INTO [CropSeasons] (
                [Id], [ZoneId], [VarietyId], [CurrentLifecycleStageId], [BaselineLifecycleId],
                [InitialSeasonalStageId], [SeasonName], [StartDate], [EndDate], [Status], [RowVersion]
            )
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, 'Mùa Test CHECK Dates', {6}, {7}, 'Active', DEFAULT);";

        var ex = Assert.ThrowsAsync<SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync(
                invalidSeasonSql,
                Guid.NewGuid(),
                zone.Id,
                variety.Id,
                lStage.Id,
                lifecycle.Id,
                sStage.Id,
                _today,
                _today.AddDays(-1));
        });

        Assert.That(ex!.Number, Is.EqualTo(547), "SQL Server must return error 547 for CK_CropSeasons_Dates CHECK constraint violation.");
        Assert.That(ex.Message, Does.Contain("CK_CropSeasons_Dates"), "Error message must explicitly identify CK_CropSeasons_Dates constraint.");
    }

    [Test]
    public async Task MigrationUpgrade_PreserveSpatialAndFinancialData_WhenUpgradedToBatch4()
    {
        Guid? orchardId = null;
        Guid? fruitTypeId = null;
        Guid? varietyId = null;
        Guid? zoneId = null;
        Guid? rowId = null;
        Guid? posId = null;
        Guid? plantId = null;
        Guid? unitId = null;
        Guid? productId = null;
        Guid? inventoryItemId = null;
        Guid? expenseId = null;

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connStr = context.Database.GetConnectionString()!;
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connStr);

        try
        {
            // 1. Establish clean baseline schema and migrate UP to Batch 3 (AddInventoryAndExpenses)
            await ResetAndMigrateToAsync(context, "20261023052600_AddInventoryAndExpenses");
            var migrator = context.GetInfrastructure().GetRequiredService<IMigrator>();

            // 2. Seed representative Batch 1 (MasterData), Batch 2 (Spatial) and Batch 3 (Financial) entities
            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Bảo Toàn", "Bến Tre", 5000.0000m);
            await context.MemberOrchards.AddAsync(orchard);
            context.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            orchardId = orchard.Id;

            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            await context.FruitTypes.AddAsync(fruitType);
            context.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
            fruitTypeId = fruitType.Id;

            var variety = Variety.Create(fruitType.Id, "Da Xanh");
            await context.Varieties.AddAsync(variety);
            context.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
            varietyId = variety.Id;

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Kilogram");
            await context.Units.AddAsync(unit);
            unitId = unit.Id;

            var product = InputProduct.Create($"Phân NPK {Guid.NewGuid():N}"[..10], "Phân bón", "Bao 50kg");
            await context.InputProducts.AddAsync(product);
            productId = product.Id;

            // Batch 2 Spatial: Zone (Polygon), PlantingRow (LineString), PlantPosition (Point), Plant
            var expectedZonePolygon = CreatePolygon(106.1, 10.1, 106.3, 10.3);
            var zoneLegacyCode = "ZN-PR1";
            var zone = Zone.Create(orchard.Id, "Khu Bảo Toàn 1", expectedZonePolygon);
            await context.Zones.AddAsync(zone);
            context.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
            zoneId = zone.Id;

            var expectedRowLine = CreateLineString(106.12, 10.12, 106.28, 10.28);
            var rowLegacyCode = "ROW-PR1";
            var row = PlantingRow.Create(zone.Id, "Hàng 1", expectedRowLine);
            await context.PlantingRows.AddAsync(row);
            context.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
            rowId = row.Id;

            var expectedPoint = CreatePoint(106.15, 10.15);
            var pos = PlantPosition.Create(row.Id, 1, expectedPoint);
            await context.PlantPositions.AddAsync(pos);
            posId = pos.Id;

            var plant = Plant.Create(pos.Id, variety.Id, _today.AddDays(-30), _today, "Cây trồng trước nâng cấp").Value;
            await context.Plants.AddAsync(plant);
            plantId = plant.Id;

            // Batch 3 Financial: InventoryItem, OperationalExpense
            var item = InventoryItem.CreateConsumableMaterial(
                orchard.Id,
                "Phân bón NPK kho",
                unit.Id,
                conversionFactor: 1.0000m,
                inputProductId: product.Id).Value;
            item.RecordStockReceipt(packageQuantity: 100m, packagePrice: 50000m, movementDate: DateTimeOffset.UtcNow);
            await context.InventoryItems.AddAsync(item);
            inventoryItemId = item.Id;

            var expense = OperationalExpense.Create(
                orchard.Id,
                _today,
                1500000.00m,
                ExpenseCategory.EquipmentRental,
                "Thuê máy xới đất",
                relatedZoneId: zone.Id,
                relatedZone: zone).Value;
            await context.OperationalExpenses.AddAsync(expense);
            expenseId = expense.Id;

            await context.SaveChangesAsync();

            // 3. Upgrade database schema to latest migration (Batch 4: 20261023155910_AddLifecycleAndCropSeasons)
            await context.Database.MigrateAsync();

            // 4. Assert all pre-existing data and relationships are preserved intact
            context.ChangeTracker.Clear();

            var reloadedVariety = await context.Varieties.AsNoTracking().FirstOrDefaultAsync(v => v.Id == varietyId);
            Assert.That(reloadedVariety, Is.Not.Null);
            Assert.That(reloadedVariety!.FruitTypeId, Is.EqualTo(fruitTypeId), "Variety must retain FruitTypeId relationship.");

            var reloadedZone = await context.Zones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == zoneId);
            Assert.That(reloadedZone, Is.Not.Null);
            Assert.That(reloadedZone!.MemberOrchardId, Is.EqualTo(orchardId), "Zone must retain MemberOrchardId relationship.");
            Assert.That(reloadedZone.ZonePolygon, Is.Not.Null);
            Assert.That(reloadedZone.ZonePolygon.SRID, Is.EqualTo(4326));
            Assert.That(reloadedZone.ZonePolygon.EqualsTopologically(expectedZonePolygon), Is.True, "ZonePolygon must be topologically equivalent before and after upgrade.");
            Assert.That(reloadedZone.ZonePolygon.EqualsExact(expectedZonePolygon), Is.True, "ZonePolygon coordinates must be preserved exact before and after upgrade.");

            var reloadedRow = await context.PlantingRows.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rowId);
            Assert.That(reloadedRow, Is.Not.Null);
            Assert.That(reloadedRow!.ZoneId, Is.EqualTo(zoneId), "PlantingRow must retain ZoneId relationship.");
            Assert.That(reloadedRow.RowLineGeometry, Is.Not.Null);
            Assert.That(reloadedRow.RowLineGeometry.SRID, Is.EqualTo(4326));
            Assert.That(reloadedRow.RowLineGeometry.EqualsTopologically(expectedRowLine), Is.True, "RowLineGeometry must be topologically equivalent before and after upgrade.");
            Assert.That(reloadedRow.RowLineGeometry.EqualsExact(expectedRowLine), Is.True, "RowLineGeometry coordinates must be preserved exact before and after upgrade.");

            var reloadedPos = await context.PlantPositions.AsNoTracking().FirstOrDefaultAsync(p => p.Id == posId);
            Assert.That(reloadedPos, Is.Not.Null);
            Assert.That(reloadedPos!.PlantingRowId, Is.EqualTo(rowId), "PlantPosition must retain PlantingRowId relationship.");
            Assert.That(reloadedPos.Coordinates, Is.Not.Null);
            Assert.That(reloadedPos.Coordinates.SRID, Is.EqualTo(4326));
            Assert.That(reloadedPos.Coordinates.EqualsTopologically(expectedPoint), Is.True, "PlantPosition coordinates must be topologically equivalent before and after upgrade.");
            Assert.That(reloadedPos.Coordinates.EqualsExact(expectedPoint), Is.True, "PlantPosition coordinates must be preserved exact before and after upgrade.");

            var reloadedPlant = await context.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == plantId);
            Assert.That(reloadedPlant, Is.Not.Null);
            Assert.That(reloadedPlant!.PlantPositionId, Is.EqualTo(posId), "Plant must retain PlantPositionId relationship.");
            Assert.That(reloadedPlant.VarietyId, Is.EqualTo(varietyId), "Plant must retain VarietyId relationship.");

            var reloadedItem = await context.InventoryItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == inventoryItemId);
            Assert.That(reloadedItem, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedItem!.MemberOrchardId, Is.EqualTo(orchardId), "InventoryItem must retain MemberOrchardId relationship.");
                Assert.That(reloadedItem.StockUnitId, Is.EqualTo(unitId), "InventoryItem must retain StockUnitId relationship.");
                Assert.That(reloadedItem.InputProductId, Is.EqualTo(productId), "InventoryItem must retain InputProductId relationship.");
                Assert.That(reloadedItem.OnHandQuantity, Is.EqualTo(100.0000m));
                Assert.That(reloadedItem.ConversionFactor, Is.EqualTo(1.0000m));
                Assert.That(reloadedItem.WeightedAverageCost, Is.EqualTo(50000.0000m));
                Assert.That(reloadedItem.Status, Is.EqualTo(InventoryItemStatus.Active));
            });

            var reloadedExpense = await context.OperationalExpenses.AsNoTracking().FirstOrDefaultAsync(e => e.Id == expenseId);
            Assert.That(reloadedExpense, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedExpense!.MemberOrchardId, Is.EqualTo(orchardId), "OperationalExpense must retain MemberOrchardId relationship.");
                Assert.That(reloadedExpense.RelatedZoneId, Is.EqualTo(zoneId), "OperationalExpense must retain RelatedZoneId relationship.");
                Assert.That(reloadedExpense.Amount, Is.EqualTo(1500000.00m));
                Assert.That(reloadedExpense.Category, Is.EqualTo(ExpenseCategory.EquipmentRental));
                Assert.That(reloadedExpense.RelatedCropSeasonId, Is.Null, "Pre-existing OperationalExpense must retain NULL RelatedCropSeasonId across Batch 4 upgrade.");
            });
        }
        finally
        {
            // Restore to latest migration and clean up seeded IDs (no catch swallowing exceptions)
            await ResetAndMigrateToAsync(context);

            context.ChangeTracker.Clear();
            if (expenseId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [OperationalExpenses] WHERE [Id] = {0}", expenseId.Value);
            }
            if (inventoryItemId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [InventoryMovements] WHERE [InventoryItemId] = {0}", inventoryItemId.Value);
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [InventoryItems] WHERE [Id] = {0}", inventoryItemId.Value);
            }
            if (plantId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [Plants] WHERE [Id] = {0}", plantId.Value);
            }
            if (posId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [PlantPositions] WHERE [Id] = {0}", posId.Value);
            }
            if (rowId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [PlantingRows] WHERE [Id] = {0}", rowId.Value);
            }
            if (zoneId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [Zones] WHERE [Id] = {0}", zoneId.Value);
            }
            if (productId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [InputProducts] WHERE [Id] = {0}", productId.Value);
            }
            if (unitId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [Units] WHERE [Id] = {0}", unitId.Value);
            }
            if (varietyId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [Varieties] WHERE [Id] = {0}", varietyId.Value);
            }
            if (fruitTypeId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [FruitTypes] WHERE [Id] = {0}", fruitTypeId.Value);
            }
            if (orchardId.HasValue)
            {
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [MemberOrchards] WHERE [Id] = {0}", orchardId.Value);
            }
        }
    }
}
