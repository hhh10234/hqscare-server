using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

/// <summary>
/// Section 5.3 6-Group SQL Persistence Verification Fixture for Batch 5 (CareTasks, Findings, Workers, Inspections).
/// Written during offline phase, pending live execution in Section 5.3 runtime verification phase.
/// </summary>
[TestFixture]
public class Phase5CareTaskPersistenceIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 10, 25);
    private static readonly DateTimeOffset _now = new(2026, 10, 25, 8, 0, 0, TimeSpan.FromHours(7));

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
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

    private static async Task ResetAndMigrateToAsync(ApplicationDbContext db, string targetMigration)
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
        await migrator.MigrateAsync(targetMigration);
    }

    // =========================================================================
    // Group 1: Fresh DB test running entire migration chain to Batch 5
    // =========================================================================
    [Test]
    public async Task Group1_FreshDatabase_EntireMigrationChain_ShouldExecuteSuccessfully()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var pendingMigrations = await db.Database.GetPendingMigrationsAsync();
        Assert.That(pendingMigrations, Is.Empty, "All migrations up to Batch 5 must be applied on fresh database.");

        var appliedMigrations = await db.Database.GetAppliedMigrationsAsync();
        Assert.Multiple(() =>
        {
            Assert.That(appliedMigrations, Contains.Item("20260922043905_InitialAuthAndUsers"));
            Assert.That(appliedMigrations, Contains.Item("20260929044954_RemoveRefreshTokenCreatedByIp"));
            Assert.That(appliedMigrations, Contains.Item("20261023155910_AddLifecycleAndCropSeasons"));
            Assert.That(appliedMigrations.Any(m => m.Contains("AddCareTasksAndFindings")), Is.True,
                "Batch 5 migration AddCareTasksAndFindings must be applied.");
            Assert.That(appliedMigrations.Any(m => m.Contains("AddTaskResourceReservedQuantity")), Is.True,
                "Batch 5 migration AddTaskResourceReservedQuantity must be applied.");
        });
    }

    // =========================================================================
    // AC17: 4-Baseline Progressive Migration Upgrade Paths
    // =========================================================================
    [Test]
    public async Task AC17_Baseline1_Auth_To_Latest_Upgrade_ShouldRetainData()
    {
        var userId = Guid.NewGuid();
        var email = $"auth_base1_{Guid.NewGuid():N}@test.com";
        var tokenHash = $"hash_{Guid.NewGuid():N}";
        var sessionId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ResetAndMigrateToAsync(db, "20260929044954_RemoveRefreshTokenCreatedByIp");

            // Seed Auth baseline data using exact schema of 20260929044954 (Role='Customer' which Phase1B migrates to 'OrchardOwner')
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO Users (Id, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
                  VALUES (@p0, @p1, 'pwd_hash', 'Baseline1 User', 'Customer', 1, 0, @p2);
                  INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, SessionId)
                  VALUES (@p3, @p0, @p4, @p5, @p2, @p6);",
                userId, email, _now, Guid.NewGuid(), tokenHash, _now.AddDays(7), sessionId);
        }

        // Migrate forward to latest
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();

            var loadedUser = await db.Users.Include(u => u.RefreshTokens).FirstOrDefaultAsync(u => u.Id == userId);
            Assert.That(loadedUser, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedUser!.Email, Is.EqualTo(email));
                Assert.That(loadedUser.FullName, Is.EqualTo("Baseline1 User"));
                Assert.That(loadedUser.Role, Is.EqualTo(Roles.OrchardOwner), "Phase1B evolution must migrate Customer role to OrchardOwner.");
                Assert.That(loadedUser.Username, Is.Not.Null.And.Not.Empty, "Phase1B evolution must populate deterministic Username.");
                Assert.That(loadedUser.RefreshTokens, Has.Count.EqualTo(1));
                Assert.That(loadedUser.RefreshTokens.First().TokenHash, Is.EqualTo(tokenHash));
                Assert.That(loadedUser.RefreshTokens.First().SessionId, Is.EqualTo(sessionId));
            });
        }
    }

    [Test]
    public async Task AC17_Baseline2_Spatial_To_Latest_Upgrade_ShouldRetainData()
    {
        var orchardId = Guid.NewGuid();
        var fruitTypeId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var positionId = Guid.NewGuid();
        var plantId = Guid.NewGuid();
        var plantingDate = _today.AddDays(-100);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ResetAndMigrateToAsync(db, "20261022153545_AddSpatialHierarchyAndPlants");

            // Seed Spatial baseline data with exact schema and SRID 4326 geometries
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
                  VALUES (@p0, @p1, 'Vườn Test Spatial', N'123 Đường Vườn, Bến Tre', 5000.0000, 'Active');
                  INSERT INTO FruitTypes (Id, Code, Name)
                  VALUES (@p2, @p3, N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
                  INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
                  VALUES (@p4, @p2, @p5, N'Bưởi Da Xanh Bến Tre');
                  INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
                  VALUES (@p6, @p0, 'Z-01', N'Khu A', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326));
                  INSERT INTO PlantingRows (Id, ZoneId, RowCode, RowName, RowLineGeometry)
                  VALUES (@p7, @p6, 'R-01', N'Hàng 1', geometry::STGeomFromText('LINESTRING(106.1 10.1, 106.2 10.2)', 4326));
                  INSERT INTO PlantPositions (Id, PlantingRowId, PositionCode, Coordinates)
                  VALUES (@p8, @p7, 1, geometry::STGeomFromText('POINT(106.15 10.15)', 4326));
                  INSERT INTO Plants (Id, PlantPositionId, VarietyId, PlantingDate, LifecycleStatus, StatusEffectiveDate)
                  VALUES (@p9, @p8, @p4, @p10, 'Active', @p10);",
                orchardId, $"VO-{Guid.NewGuid():N}"[..10],
                fruitTypeId, $"FT-{Guid.NewGuid():N}"[..10],
                varietyId, $"VR-{Guid.NewGuid():N}"[..10],
                zoneId, rowId, positionId, plantId, plantingDate);
        }

        // Migrate forward to latest
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();

            // Assert Zone polygon geometry and SRID 4326
            var loadedZone = await db.Zones.FindAsync(zoneId);
            Assert.That(loadedZone, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(db.Entry(loadedZone!).Property<string>("ZoneCode").CurrentValue, Is.EqualTo("Z-01"));
                Assert.That(loadedZone.ZonePolygon.SRID, Is.EqualTo(4326));
                Assert.That(loadedZone.ZonePolygon.IsValid, Is.True);
                Assert.That(loadedZone.MemberOrchardId, Is.EqualTo(orchardId));
            });

            // Assert PlantingRow geometry and SRID 4326
            var loadedRow = await db.PlantingRows.FindAsync(rowId);
            Assert.That(loadedRow, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(db.Entry(loadedRow!).Property<string>("RowCode").CurrentValue, Is.EqualTo("R-01"));
                Assert.That(loadedRow.ZoneId, Is.EqualTo(zoneId));
                Assert.That(loadedRow.RowLineGeometry.SRID, Is.EqualTo(4326));
                Assert.That(loadedRow.RowLineGeometry.IsValid, Is.True);
            });

            // Assert PlantPosition geometry and SRID 4326
            var loadedPos = await db.PlantPositions.FindAsync(positionId);
            Assert.That(loadedPos, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedPos!.PositionCode, Is.EqualTo(1));
                Assert.That(loadedPos.PlantingRowId, Is.EqualTo(rowId));
                Assert.That(loadedPos.Coordinates.SRID, Is.EqualTo(4326));
                Assert.That(loadedPos.Coordinates.IsValid, Is.True);
            });

            // Assert Plant data preservation
            var loadedPlant = await db.Plants.FindAsync(plantId);
            Assert.That(loadedPlant, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedPlant!.PlantPositionId, Is.EqualTo(positionId));
                Assert.That(loadedPlant.VarietyId, Is.EqualTo(varietyId));
                Assert.That(loadedPlant.PlantingDate, Is.EqualTo(plantingDate));
                Assert.That(loadedPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
                Assert.That(loadedPlant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            });
        }
    }

    [Test]
    public async Task AC17_Baseline3_InventoryAndExpenses_To_Latest_Upgrade_ShouldRetainData()
    {
        var orchardId = Guid.NewGuid();
        var unitKgId = Guid.NewGuid();
        var unitPcsId = Guid.NewGuid();
        var materialItemId = Guid.NewGuid();
        var toolItemId = Guid.NewGuid();
        var expenseId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ResetAndMigrateToAsync(db, "20261023052600_AddInventoryAndExpenses");

            // Seed Inventory & Expenses baseline data:
            // Material and Tool with fractional decimal(18,4) and Expense with decimal(18,2)
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
                  VALUES (@p0, @p1, N'Vườn Test Inventory', N'Ấp 1, Xã Tân Phú, Tiền Giang', 7000.0000, 'Active');
                  INSERT INTO Units (Id, Code, Name, Description, Status)
                  VALUES (@p2, @p3, N'Kilogram', N'Đơn vị đo khối lượng', 'Active'),
                         (@p4, @p5, N'Cái', N'Đơn vị đếm cái', 'Active');
                  INSERT INTO InventoryItems (Id, MemberOrchardId, ItemType, ItemName, StockUnitId, ConversionFactor, OnHandQuantity, ReservedQuantity, AvailableQuantity, DamagedQuantity, LostQuantity, RetiredQuantity, Status)
                  VALUES (@p6, @p0, 'ConsumableMaterial', N'Phân NPK 16-16-8', @p2, 1.0000, 50.1234, 12.3456, 0.0000, 0.0000, 0.0000, 0.0000, 'Active'),
                         (@p7, @p0, 'ReusableTool', N'Kéo Cắt Cành', @p4, 1.0000, 10.0000, 2.0000, 8.0000, 0.0000, 0.0000, 0.0000, 'Active');
                  INSERT INTO OperationalExpenses (Id, MemberOrchardId, ExpenseDate, Amount, Category, Note, RelatedCareTaskId)
                  VALUES (@p8, @p0, @p9, 350000.75, N'EquipmentRental', N'Thuê máy xới đất', NULL);",
                orchardId, $"VO-{Guid.NewGuid():N}"[..10],
                unitKgId, $"U-{Guid.NewGuid():N}"[..8],
                unitPcsId, $"U-{Guid.NewGuid():N}"[..8],
                materialItemId, toolItemId, expenseId, _today);
        }

        // Migrate forward to latest
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();

            // Verify ConsumableMaterial decimal(18,4) fractional precision and semantics
            var loadedMaterial = await db.InventoryItems.FindAsync(materialItemId);
            Assert.That(loadedMaterial, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedMaterial!.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
                Assert.That(loadedMaterial.OnHandQuantity, Is.EqualTo(50.1234m), "OnHandQuantity must preserve decimal(18,4) fractional precision.");
                Assert.That(loadedMaterial.ReservedQuantity, Is.EqualTo(12.3456m), "ReservedQuantity must preserve decimal(18,4) fractional precision.");
                Assert.That(loadedMaterial.AvailableQuantity, Is.EqualTo(0.0000m), "Material AvailableQuantity column is always 0.");
                Assert.That(loadedMaterial.MaterialAvailableQuantity, Is.EqualTo(37.7778m),
                    "MaterialAvailableQuantity must equal OnHandQuantity (50.1234) - ReservedQuantity (12.3456) = 37.7778.");
            });

            // Verify ReusableTool decimal(18,4) precision and pool distribution
            var loadedTool = await db.InventoryItems.FindAsync(toolItemId);
            Assert.That(loadedTool, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedTool!.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
                Assert.That(loadedTool.AvailableQuantity, Is.EqualTo(8.0000m), "Tool AvailableQuantity must be 8.0000.");
                Assert.That(loadedTool.ReservedQuantity, Is.EqualTo(2.0000m), "Tool ReservedQuantity must be 2.0000.");
                Assert.That(loadedTool.OnHandQuantity, Is.EqualTo(10.0000m), "Tool OnHandQuantity must be 10.0000.");
            });

            // Verify OperationalExpense preservation
            var loadedExpense = await db.OperationalExpenses.FindAsync(expenseId);
            Assert.That(loadedExpense, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedExpense!.Amount, Is.EqualTo(350000.75m), "Expense Amount must preserve decimal(18,2).");
                Assert.That(loadedExpense.Category, Is.EqualTo(ExpenseCategory.EquipmentRental));
                Assert.That(loadedExpense.Note, Is.EqualTo("Thuê máy xới đất"));
                Assert.That(loadedExpense.RelatedCareTaskId, Is.Null, "RelatedCareTaskId must remain NULL across upgrade.");
            });
        }
    }

    [Test]
    public async Task AC17_Baseline4_LifecycleAndCropSeasons_To_Latest_Upgrade_ShouldRetainData()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var fruitTypeId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var lifecycleId = Guid.NewGuid();
        var lStageId = Guid.NewGuid();
        var sStageId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var seasonStageId = Guid.NewGuid();
        var startDate = _today.AddDays(-30);
        var reviewDate = _today.AddDays(60);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ResetAndMigrateToAsync(db, "20261023155910_AddLifecycleAndCropSeasons");

            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
                  VALUES (@p0, @p1, N'Vườn Test Lifecycle', N'Xã Tân Thuận Đông, TP Cao Lãnh, Đồng Tháp', 8000.0000, 'Active');
                  INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
                  VALUES (@p2, @p0, 'Z-LC', N'Khu Mùa Vụ', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326));
                  INSERT INTO FruitTypes (Id, Code, Name)
                  VALUES (@p3, @p4, N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
                  INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
                  VALUES (@p5, @p3, @p6, N'Xoài Cát Chu Cao Lãnh');
                  INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, Version, EffectiveDate, IsCurrent)
                  VALUES (@p7, @p0, @p5, 1, @p8, 1);
                  INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
                  VALUES (@p9, @p7, 1, N'Kinh doanh');
                  INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
                  VALUES (@p10, @p9, 1, N'Nuôi trái');
                  INSERT INTO CropSeasons (Id, ZoneId, VarietyId, CurrentLifecycleStageId, BaselineLifecycleId, InitialSeasonalStageId, SeasonName, StartDate, Status)
                  VALUES (@p11, @p2, @p5, @p9, @p7, @p10, N'Mùa Vụ Xoài 2026', @p8, 'Active');
                  INSERT INTO CropSeasonStages (Id, CropSeasonId, SeasonalStageId, StageOrder, StageName, Status, ExpectedReviewDate)
                  VALUES (@p12, @p11, @p10, 1, N'Giai đoạn Nuôi trái', 'Active', @p13);",
                orchardId, $"VO-{Guid.NewGuid():N}"[..10],
                zoneId, fruitTypeId, $"FT-{Guid.NewGuid():N}"[..10],
                varietyId, $"VR-{Guid.NewGuid():N}"[..10],
                lifecycleId, startDate, lStageId, sStageId, seasonId, seasonStageId, reviewDate);
        }

        // Migrate forward to latest
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();

            // Verify CropSeason preservation and relationships
            var loadedSeason = await db.CropSeasons.FindAsync(seasonId);
            Assert.That(loadedSeason, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedSeason!.SeasonName, Is.EqualTo("Mùa Vụ Xoài 2026"));
                Assert.That(loadedSeason.ZoneId, Is.EqualTo(zoneId));
                Assert.That(loadedSeason.VarietyId, Is.EqualTo(varietyId));
                Assert.That(loadedSeason.CurrentLifecycleStageId, Is.EqualTo(lStageId));
                Assert.That(loadedSeason.BaselineLifecycleId, Is.EqualTo(lifecycleId));
                Assert.That(loadedSeason.InitialSeasonalStageId, Is.EqualTo(sStageId));
                Assert.That(loadedSeason.StartDate, Is.EqualTo(startDate));
                Assert.That(loadedSeason.Status, Is.EqualTo(CropSeasonStatus.Active));
            });

            // Verify VarietyLifecycle and stages
            var loadedLifecycle = await db.VarietyLifecycles.FindAsync(lifecycleId);
            Assert.That(loadedLifecycle, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedLifecycle!.MemberOrchardId, Is.EqualTo(orchardId));
                Assert.That(loadedLifecycle.VarietyId, Is.EqualTo(varietyId));
                Assert.That(loadedLifecycle.Version, Is.EqualTo(1));
                Assert.That(loadedLifecycle.IsCurrent, Is.True);
            });

            var loadedLStage = await db.LifecycleStages.FindAsync(lStageId);
            Assert.That(loadedLStage, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedLStage!.VarietyLifecycleId, Is.EqualTo(lifecycleId));
                Assert.That(loadedLStage.StageOrder, Is.EqualTo(1));
                Assert.That(loadedLStage.StageName, Is.EqualTo("Kinh doanh"));
            });

            var loadedSStage = await db.SeasonalStages.FindAsync(sStageId);
            Assert.That(loadedSStage, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedSStage!.LifecycleStageId, Is.EqualTo(lStageId));
                Assert.That(loadedSStage.StageOrder, Is.EqualTo(1));
                Assert.That(loadedSStage.StageName, Is.EqualTo("Nuôi trái"));
            });

            // Verify CropSeasonStage
            var loadedSeasonStage = await db.CropSeasonStages.FindAsync(seasonStageId);
            Assert.That(loadedSeasonStage, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(loadedSeasonStage!.CropSeasonId, Is.EqualTo(seasonId));
                Assert.That(loadedSeasonStage.SeasonalStageId, Is.EqualTo(sStageId));
                Assert.That(loadedSeasonStage.StageOrder, Is.EqualTo(1));
                Assert.That(loadedSeasonStage.StageName, Is.EqualTo("Giai đoạn Nuôi trái"));
                Assert.That(loadedSeasonStage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
                Assert.That(loadedSeasonStage.ExpectedReviewDate, Is.EqualTo(reviewDate));
            });
        }
    }

    // =========================================================================
    // AC18: Baseline Batch 4 to Latest Batch 5 Schema & FK Verification
    // =========================================================================
    [Test]
    public async Task AC18_BaselineBatch4_To_LatestBatch5_Upgrade_SchemaAndFkVerification()
    {
        var expenseId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ResetAndMigrateToAsync(db, "20261023155910_AddLifecycleAndCropSeasons");

            // Seed Batch 4 data: MemberOrchard and OperationalExpense with RelatedCareTaskId NULL
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
                  VALUES (@p0, @p1, @p2, @p3, @p4, 'Active');
                  INSERT INTO OperationalExpenses (Id, MemberOrchardId, ExpenseDate, Amount, Category, Note, RelatedCareTaskId)
                  VALUES (@p5, @p0, @p6, 250000.00, N'EquipmentRental', N'Thuê máy phát cỏ', NULL);",
                orchardId,
                $"VO-{Guid.NewGuid():N}"[..10],
                "Vườn Test AC18",
                "Ấp 2, Xã Long Khánh, Tiền Giang",
                6000.0000m,
                expenseId,
                _today);
        }

        // Upgrade forward to latest Batch 5
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();

            // 1. Verify table existence for 9 Batch 5 entities
            var tables = await db.Database.SqlQueryRaw<string>(
                "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'")
                .ToListAsync();

            string[] expectedTables =
            [
                "Workers",
                "CareTasks",
                "CareTaskPlants",
                "CareTaskWorkers",
                "TaskResources",
                "ProgressUpdates",
                "InspectionResults",
                "Findings",
                "FindingObservations"
            ];

            Assert.Multiple(() =>
            {
                foreach (var table in expectedTables)
                {
                    Assert.That(tables, Contains.Item(table), $"Table '{table}' must exist in SQL Server schema.");
                }
            });

            // 2. Verify FK_OperationalExpenses_CareTasks_RelatedCareTaskId is trusted and ON DELETE SET NULL
            var fkRecord = await db.Database.SqlQueryRaw<int?>(
                @"SELECT CAST(is_not_trusted AS int) AS Value FROM sys.foreign_keys WHERE name = 'FK_OperationalExpenses_CareTasks_RelatedCareTaskId'")
                .SingleOrDefaultAsync();

            Assert.That(fkRecord, Is.Not.Null, "FK_OperationalExpenses_CareTasks_RelatedCareTaskId must exist in sys.foreign_keys.");
            Assert.That(fkRecord!.Value, Is.EqualTo(0), "FK_OperationalExpenses_CareTasks_RelatedCareTaskId must be trusted (WITH CHECK).");

            var deleteAction = await db.Database.SqlQueryRaw<string>(
                @"SELECT delete_referential_action_desc AS Value FROM sys.foreign_keys WHERE name = 'FK_OperationalExpenses_CareTasks_RelatedCareTaskId'")
                .SingleOrDefaultAsync();
            Assert.That(deleteAction, Is.Not.Null, "Foreign key record must return delete action.");
            Assert.That(deleteAction, Is.EqualTo("SET_NULL"), "FK_OperationalExpenses_CareTasks_RelatedCareTaskId must be ON DELETE SET NULL.");

            // 3. Verify CHECK constraint CK_TaskResources_ReservedQuantity_Range exists on TaskResources
            var chkRecord = await db.Database.SqlQueryRaw<string>(
                @"SELECT definition AS Value FROM sys.check_constraints WHERE name = 'CK_TaskResources_ReservedQuantity_Range'")
                .SingleOrDefaultAsync();
            Assert.That(chkRecord, Is.Not.Null, "CK_TaskResources_ReservedQuantity_Range must exist in sys.check_constraints.");
            Assert.That(chkRecord, Contains.Substring("[ReservedQuantity]>=(0)"), "Check constraint must enforce lower bound.");
            Assert.That(chkRecord, Contains.Substring("[ReservedQuantity]<=[PlannedQuantity]"), "Check constraint must enforce upper bound.");

            // 4. Verify existing OperationalExpense data preserved
            var expense = await db.OperationalExpenses.FindAsync(expenseId);
            Assert.That(expense, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(expense!.Amount, Is.EqualTo(250000.00m));
                Assert.That(expense.Category, Is.EqualTo(ExpenseCategory.EquipmentRental));
                Assert.That(expense.Note, Is.EqualTo("Thuê máy phát cỏ"));
                Assert.That(expense.RelatedCareTaskId, Is.Null, "RelatedCareTaskId must remain NULL across upgrade.");
            });
        }
    }

    // =========================================================================
    // AC19: Pre-Migration Token Continuity Across Migration Boundaries
    // =========================================================================
    [Test]
    public async Task AC19_BaselineBatch4_PreMigrationTokenContinuity_ShouldPreserveAuth()
    {
        var jwtGenerator = _factory.Services.GetRequiredService<IJwtTokenGenerator>();
        var timeProvider = _factory.Services.GetRequiredService<TimeProvider>();
        var tokenOptions = _factory.Services.GetRequiredService<IOptions<TokenOptions>>().Value;

        var username = $"usr_{Guid.NewGuid():N}"[..12];
        var email = $"auth_ac19_{Guid.NewGuid():N}@test.com";
        var user = User.Create(
            username,
            email,
            "pwd_hash_ac19",
            "Auth Continuity User");

        var sessionId = Guid.NewGuid();
        var (accessToken, _) = jwtGenerator.GenerateAccessToken(user, sessionId);
        var rawRefreshToken = jwtGenerator.GenerateRefreshToken();
        var refreshTokenHash = jwtGenerator.HashRefreshToken(rawRefreshToken);

        var utcNow = timeProvider.GetUtcNow();
        var loginAt = utcNow.AddMinutes(-5);
        var expiresAt = utcNow.AddDays(tokenOptions.RefreshTokenDays);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await ResetAndMigrateToAsync(db, "20261023155910_AddLifecycleAndCropSeasons");

            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO Users (Id, Username, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
                  VALUES (@p0, @p1, @p2, @p3, @p4, @p5, 1, 0, @p6);
                  INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, SessionId)
                  VALUES (@p7, @p0, @p8, @p9, @p6, @p10);",
                user.Id,
                user.Username,
                user.Email,
                user.PasswordHash,
                user.FullName,
                user.Role,
                loginAt,
                Guid.NewGuid(),
                refreshTokenHash,
                expiresAt,
                sessionId);
        }

        // Upgrade to latest Batch 5 schema
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
        }

        // Call HTTP endpoints with the pre-migration token using client from the same factory
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var meResponse = await client.GetAsync("/api/account/me");
        Assert.That(meResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "GET /api/account/me must return 200 OK using token granted prior to migration.");
        var userProfile = await meResponse.Content.ReadFromJsonAsync<UserProfileDto>();
        Assert.That(userProfile, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(userProfile!.Id, Is.EqualTo(user.Id), "Returned profile Id must match seeded user Id.");
            Assert.That(userProfile.Email, Is.EqualTo(user.Email), "Returned profile Email must match seeded user Email.");
            Assert.That(userProfile.Username, Is.EqualTo(user.Username), "Returned profile Username must match seeded user Username.");
            Assert.That(userProfile.Role, Is.EqualTo(user.Role), "Returned profile Role must match seeded user Role.");
        });

        var refreshResponse = await client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = rawRefreshToken });
        Assert.That(refreshResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "POST /api/auth/refresh-token must return 200 OK using refresh token issued prior to migration.");
        var authResponse = await refreshResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.That(authResponse, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(authResponse!.AccessToken, Is.Not.Null.And.Not.Empty, "Refreshed access token must be returned.");
            Assert.That(authResponse.RefreshToken, Is.Not.Null.And.Not.Empty, "Rotated refresh token must be returned.");
            Assert.That(authResponse.Role, Is.EqualTo(user.Role), "Returned role must match user role.");
        });

        // Verify token rotation and session continuity in database
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userTokens = await db.RefreshTokens
                .Where(t => t.UserId == user.Id)
                .ToListAsync();

            Assert.That(userTokens, Has.Count.EqualTo(2), "Old token revoked and new rotated token added.");
            var oldToken = userTokens.FirstOrDefault(t => t.TokenHash == refreshTokenHash);
            Assert.That(oldToken, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(oldToken!.RevokedAt, Is.Not.Null, "Old token must be revoked.");
                Assert.That(oldToken.ReplacedByTokenHash, Is.Not.Null, "Old token must record ReplacedByTokenHash.");
                Assert.That(oldToken.SessionId, Is.EqualTo(sessionId), "Old token session ID must match original session.");
            });

            var rotatedToken = userTokens.FirstOrDefault(t => t.TokenHash != refreshTokenHash);
            Assert.That(rotatedToken, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(rotatedToken!.RevokedAt, Is.Null, "New rotated token must not be revoked.");
                Assert.That(rotatedToken.SessionId, Is.EqualTo(sessionId), "New rotated token must preserve SessionId.");
                Assert.That(rotatedToken.TokenHash, Is.EqualTo(oldToken!.ReplacedByTokenHash), "Rotated token hash must match ReplacedByTokenHash.");
            });
        }
    }

    // =========================================================================
    // C1: 6-Scope Roundtrip Persistence Lifecycle
    // =========================================================================
    [Test]
    public async Task C1_RoundTrip_CareTask_WithCompletionPayloadAndResources_ShouldPersistAndReload()
    {
        Guid careTaskId;
        Guid ownerUserId;
        Guid workerId;
        Guid materialId;
        Guid toolId;
        Guid photo1Id;
        Guid photo2Id;

        // Scope 1: Create Task + Resources (Scheduled) + Join Worker -> Save
        using (var scope1 = _factory.Services.CreateScope())
        {
            var db = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // 1. Owner User
            var owner = User.Create($"owner_{Guid.NewGuid():N}"[..12], $"owner_{Guid.NewGuid():N}@test.com", "hash", "Chủ Vườn");
            await db.Users.AddAsync(owner);
            ownerUserId = owner.Id;

            // 2. MemberOrchard & Zone
            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Test RoundTrip", "Bến Tre", 5000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

            var zoneLegacyCode = "Z01";
            var zone = Zone.Create(orchard.Id, "Khu 1", CreatePolygon(106, 10, 106.1, 10.1));
            await db.Zones.AddAsync(zone);
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;

            // 3. VarietyLifecycle, CropSeason, CropSeasonStage
            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            await db.FruitTypes.AddAsync(fruitType);
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);

            var variety = Variety.Create(fruitType.Id, "Bưởi DX Bến Tre");
            await db.Varieties.AddAsync(variety);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);

            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, _today, 1).Value;
            var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
            var sStage = lStage.AddSeasonalStage(10, "Ra hoa").Value;
            await db.VarietyLifecycles.AddAsync(lifecycle);

            var season = CropSeason.Create(zone.Id, variety.Id, lStage.Id, lifecycle.Id, sStage.Id, "Mùa Vụ 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;
            var stage = season.AddStage(sStage.Id, 10, "Giai đoạn 1", _today.AddDays(30)).Value;
            await db.CropSeasons.AddAsync(season);

            // 4. Units & InventoryItems (Material + ReusableTool)
            var unitKg = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Kg", "kg");
            var unitPcs = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Cái", "cai");
            await db.Units.AddRangeAsync(unitKg, unitPcs);

            var material = InventoryItem.CreateConsumableMaterial(orchard.Id, "Phân Hữu Cơ", unitKg.Id).Value;
            material.RecordStockReceipt(100m, 20000m, _now);
            await db.InventoryItems.AddAsync(material);
            materialId = material.Id;

            Assert.Multiple(() =>
            {
                Assert.That(material.OnHandQuantity, Is.EqualTo(100m));
                Assert.That(material.ReservedQuantity, Is.EqualTo(0m));
                Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(100m));
                Assert.That(material.AvailableQuantity, Is.EqualTo(0m));
            });

            var tool = InventoryItem.CreateReusableTool(orchard.Id, "Kéo Cắt Cành", unitPcs.Id).Value;
            tool.RecordToolPurchase(5, 150000m, _now);
            await db.InventoryItems.AddAsync(tool);
            toolId = tool.Id;

            Assert.Multiple(() =>
            {
                Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            });

            // 5. Worker (authentic worker entity, no fake user)
            var worker = Worker.Create(orchard.Id, "Trần Văn B", "0912345678", _now).Value;
            await db.Workers.AddAsync(worker);
            workerId = worker.Id;

            // 6. CareTask Lifecycle: Create Routine Task + Resources (Scheduled) + Join Worker
            var careTaskResult = CareTask.CreateRoutine(
                orchard.Id,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                executionDate: _today.AddDays(1),
                executionMethod: CareTaskExecutionMethod.Worker,
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone);
            Assert.That(careTaskResult.IsSuccess, Is.True, $"CreateRoutine must succeed: {careTaskResult.Error?.Description}");
            var careTask = careTaskResult.Value;
            careTaskId = careTask.Id;

            // 7. Attachments with EntityId = careTaskId, UploadedBy = ownerUserId, ActorType = ActorType.User (F2)
            var photo1 = Attachment.Create("CareTask", careTaskId, FileType.Photo, DocumentKind.CompletionPhoto, "https://storage.hqscare.com/p1.jpg", "p1.jpg", "image/jpeg", 2048, ownerUserId, ActorType.User, _now);
            var photo2 = Attachment.Create("CareTask", careTaskId, FileType.Photo, DocumentKind.CompletionPhoto, "https://storage.hqscare.com/p2.jpg", "p2.jpg", "image/jpeg", 3072, ownerUserId, ActorType.User, _now.AddHours(5));
            await db.Attachments.AddRangeAsync(photo1, photo2);
            photo1Id = photo1.Id;
            photo2Id = photo2.Id;

            var addMatRes = careTask.AddPlannedResource(material, 15m, _now);
            Assert.That(addMatRes.IsSuccess, Is.True, $"AddPlannedResource material must succeed: {addMatRes.Error?.Description}");

            var addToolRes = careTask.AddPlannedResource(tool, 1m, _now);
            Assert.That(addToolRes.IsSuccess, Is.True, $"AddPlannedResource tool must succeed: {addToolRes.Error?.Description}");

            Assert.Multiple(() =>
            {
                Assert.That(material.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(material.OnHandQuantity, Is.EqualTo(100m));
                Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(85m));
                Assert.That(material.AvailableQuantity, Is.EqualTo(0m));
                Assert.That(tool.AvailableQuantity, Is.EqualTo(4m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(1m));
            });

            careTask.ActivateInvitation("hash_token_abc123", "protected_token_xyz");
            var joinRes = careTask.JoinWorker(worker, _now);
            Assert.That(joinRes.IsSuccess, Is.True, $"JoinWorker must succeed: {joinRes.Error?.Description}");

            await db.CareTasks.AddAsync(careTask);
            await db.SaveChangesAsync();
        }

        // Scope 2: Reload -> Verify Scheduled state & own resources & global inventory from DB -> Start -> AddProgress -> Round 1 Completion -> Save
        using (var scope2 = _factory.Services.CreateScope())
        {
            var db = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks
                .Include(t => t.Resources)
                .Include(t => t.AssignedWorkers)
                .FirstAsync(t => t.Id == careTaskId);

            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.AssignedWorkers, Has.Count.EqualTo(1));
            Assert.That(task.AssignedWorkers.First().WorkerId, Is.EqualTo(workerId));

            var matRes = task.Resources.First(r => r.InventoryItemId == materialId);
            var toolRes = task.Resources.First(r => r.InventoryItemId == toolId);
            Assert.Multiple(() =>
            {
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(15m), "R2: ReservedQuantity must be persisted across DbContext scopes.");
                Assert.That(matRes.PlannedQuantity, Is.EqualTo(15m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(1m), "R2: Tool ReservedQuantity must be persisted across DbContext scopes.");
                Assert.That(toolRes.PlannedQuantity, Is.EqualTo(1m));
            });

            // Verify global inventory from DB at Scope 2
            var matItem = await db.InventoryItems.FirstAsync(i => i.Id == materialId);
            var toolItem = await db.InventoryItems.FirstAsync(i => i.Id == toolId);
            Assert.Multiple(() =>
            {
                Assert.That(matItem.OnHandQuantity, Is.EqualTo(100m));
                Assert.That(matItem.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(matItem.MaterialAvailableQuantity, Is.EqualTo(85m));
                Assert.That(matItem.AvailableQuantity, Is.EqualTo(0m));

                Assert.That(toolItem.AvailableQuantity, Is.EqualTo(4m));
                Assert.That(toolItem.ReservedQuantity, Is.EqualTo(1m));
            });

            var startRes = task.Start(_now);
            Assert.That(startRes.IsSuccess, Is.True, $"Start must succeed: {startRes.Error?.Description}");

            var progRes = task.AddProgress(workerId, _now.AddHours(2), "Tiến độ 50%");
            Assert.That(progRes.IsSuccess, Is.True, $"AddProgress must succeed: {progRes.Error?.Description}");

            var compRes = task.ReportCompletion(_now.AddHours(4), [photo1Id], "Hoàn thành lần 1", workerId);
            Assert.That(compRes.IsSuccess, Is.True, $"ReportCompletion must succeed: {compRes.Error?.Description}");

            await db.SaveChangesAsync();
        }

        // Scope 3: Reload -> Verify InProgress/Completed Round 1 payload & timestamps & photos & worker from DB -> Request Rework (Round 1 moves to History) -> Save
        using (var scope3 = _factory.Services.CreateScope())
        {
            var db = scope3.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks
                .Include(t => t.Resources)
                .Include(t => t.ProgressUpdates)
                .FirstAsync(t => t.Id == careTaskId);

            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.CurrentCompletion, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(task.CurrentCompletion!.CompletedByWorkerId, Is.EqualTo(workerId));
                Assert.That(task.CurrentCompletion.CompletedAt, Is.EqualTo(_now.AddHours(4)));
                Assert.That(task.CurrentCompletion.CompletionNotes, Is.EqualTo("Hoàn thành lần 1"));
                Assert.That(task.CurrentCompletion.PhotoAttachmentIds, Contains.Item(photo1Id));
                Assert.That(task.CompletionHistory, Is.Empty);

                Assert.That(task.ProgressUpdates, Has.Count.EqualTo(1));
                Assert.That(task.ProgressUpdates.First().WorkerId, Is.EqualTo(workerId));
                Assert.That(task.ProgressUpdates.First().UpdateTime, Is.EqualTo(_now.AddHours(2)));
                Assert.That(task.ProgressUpdates.First().Note, Is.EqualTo("Tiến độ 50%"));
            });

            // Check own resources and global inventory still reserved
            var matRes = task.Resources.First(r => r.InventoryItemId == materialId);
            var toolRes = task.Resources.First(r => r.InventoryItemId == toolId);
            Assert.Multiple(() =>
            {
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(1m));
            });

            var matItem = await db.InventoryItems.FirstAsync(i => i.Id == materialId);
            var toolItem = await db.InventoryItems.FirstAsync(i => i.Id == toolId);
            Assert.Multiple(() =>
            {
                Assert.That(matItem.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(toolItem.ReservedQuantity, Is.EqualTo(1m));
            });

            var reworkRes = task.RequestRework(ownerUserId, ownerUserId, "Cần cắt tỉa kỹ hơn ở tán ngoài", _now.AddHours(5));
            Assert.That(reworkRes.IsSuccess, Is.True, $"RequestRework must succeed: {reworkRes.Error?.Description}");

            await db.SaveChangesAsync();
        }

        // Scope 4: Reload -> Verify Round 1 in History with rework request timestamps, reason, user -> Round 2 Completion -> Save
        using (var scope4 = _factory.Services.CreateScope())
        {
            var db = scope4.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks
                .Include(t => t.Resources)
                .FirstAsync(t => t.Id == careTaskId);

            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(task.CurrentCompletion, Is.Null);
            Assert.That(task.CompletionHistory, Has.Count.EqualTo(1));
            Assert.Multiple(() =>
            {
                var hist = task.CompletionHistory[0];
                Assert.That(hist.CompletedByWorkerId, Is.EqualTo(workerId));
                Assert.That(hist.CompletedAt, Is.EqualTo(_now.AddHours(4)));
                Assert.That(hist.CompletionNotes, Is.EqualTo("Hoàn thành lần 1"));
                Assert.That(hist.PhotoAttachmentIds, Contains.Item(photo1Id));
                Assert.That(hist.ReworkRequestedByUserId, Is.EqualTo(ownerUserId));
                Assert.That(hist.ReworkRequestedAt, Is.EqualTo(_now.AddHours(5)));
                Assert.That(hist.ReworkReason, Is.EqualTo("Cần cắt tỉa kỹ hơn ở tán ngoài"));
            });

            // Check own resources and global inventory still preserved
            var matRes = task.Resources.First(r => r.InventoryItemId == materialId);
            var toolRes = task.Resources.First(r => r.InventoryItemId == toolId);
            Assert.Multiple(() =>
            {
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(1m));
            });

            var matItem = await db.InventoryItems.FirstAsync(i => i.Id == materialId);
            var toolItem = await db.InventoryItems.FirstAsync(i => i.Id == toolId);
            Assert.Multiple(() =>
            {
                Assert.That(matItem.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(toolItem.ReservedQuantity, Is.EqualTo(1m));
            });

            var comp2Res = task.ReportCompletion(_now.AddHours(6), [photo2Id], "Đã khắc phục hoàn chỉnh", workerId);
            Assert.That(comp2Res.IsSuccess, Is.True, $"ReportCompletion round 2 must succeed: {comp2Res.Error?.Description}");

            await db.SaveChangesAsync();
        }

        // Scope 5: Reload -> Verify Current (Round 2) and History (Round 1) and own/global inventory BEFORE Verify -> Execute Verify -> Save
        using (var scope5 = _factory.Services.CreateScope())
        {
            var db = scope5.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks
                .Include(t => t.Resources)
                .FirstAsync(t => t.Id == careTaskId);

            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.CurrentCompletion, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(task.CurrentCompletion!.CompletedByWorkerId, Is.EqualTo(workerId));
                Assert.That(task.CurrentCompletion.CompletedAt, Is.EqualTo(_now.AddHours(6)));
                Assert.That(task.CurrentCompletion.CompletionNotes, Is.EqualTo("Đã khắc phục hoàn chỉnh"));
                Assert.That(task.CurrentCompletion.PhotoAttachmentIds, Contains.Item(photo2Id));

                Assert.That(task.CompletionHistory, Has.Count.EqualTo(1));
                var hist = task.CompletionHistory[0];
                Assert.That(hist.CompletedByWorkerId, Is.EqualTo(workerId));
                Assert.That(hist.CompletedAt, Is.EqualTo(_now.AddHours(4)));
                Assert.That(hist.ReworkRequestedAt, Is.EqualTo(_now.AddHours(5)));
                Assert.That(hist.ReworkReason, Is.EqualTo("Cần cắt tỉa kỹ hơn ở tán ngoài"));
            });

            var mat = await db.InventoryItems.FirstAsync(i => i.Id == materialId);
            var tl = await db.InventoryItems.FirstAsync(i => i.Id == toolId);

            // Verify own resources and global inventory before verification
            var matRes = task.Resources.First(r => r.InventoryItemId == materialId);
            var toolRes = task.Resources.First(r => r.InventoryItemId == toolId);
            Assert.Multiple(() =>
            {
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(1m));
                Assert.That(mat.OnHandQuantity, Is.EqualTo(100m));
                Assert.That(mat.ReservedQuantity, Is.EqualTo(15m));
                Assert.That(tl.AvailableQuantity, Is.EqualTo(4m));
                Assert.That(tl.ReservedQuantity, Is.EqualTo(1m));
            });

            var verifyResult = task.Verify(
                actorUserId: ownerUserId,
                orchardOwnerUserId: ownerUserId,
                verifiedAt: _now.AddHours(7),
                resourceVerifications:
                [
                    TaskResourceVerificationInput.ForMaterial(mat, 15m),
                    TaskResourceVerificationInput.ForTool(tl, 1m, 0m, 0m)
                ],
                actualVerifiedDate: _today.AddDays(1),
                totalLaborCost: 250000m);

            Assert.That(verifyResult.IsSuccess, Is.True, $"Verify must succeed: {verifyResult.Error?.Description}");
            await db.SaveChangesAsync();
        }

        // Scope 6: Final check / đối chiếu cuối (assert payload, timestamps, worker, attachments, own reservation=0, global inventory)
        using (var readScope = _factory.Services.CreateScope())
        {
            var readDb = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var reloaded = await readDb.CareTasks
                .Include(t => t.Resources)
                .Include(t => t.AssignedWorkers)
                .Include(t => t.ProgressUpdates)
                .FirstOrDefaultAsync(t => t.Id == careTaskId);

            Assert.That(reloaded, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloaded!.Status, Is.EqualTo(CareTaskStatus.Verified));
                Assert.That(reloaded.TotalLaborCost, Is.EqualTo(250000m));
                Assert.That(reloaded.VerifiedByUserId, Is.EqualTo(ownerUserId));
                Assert.That(reloaded.VerifiedAt, Is.EqualTo(_now.AddHours(7)));
                Assert.That(reloaded.Resources, Has.Count.EqualTo(2));
                Assert.That(reloaded.AssignedWorkers, Has.Count.EqualTo(1));
                Assert.That(reloaded.ProgressUpdates, Has.Count.EqualTo(1));

                // Current Completion (Round 2)
                Assert.That(reloaded.CurrentCompletion, Is.Not.Null);
                Assert.That(reloaded.CurrentCompletion!.CompletedByWorkerId, Is.EqualTo(workerId));
                Assert.That(reloaded.CurrentCompletion.CompletedAt, Is.EqualTo(_now.AddHours(6)));
                Assert.That(reloaded.CurrentCompletion.CompletionNotes, Is.EqualTo("Đã khắc phục hoàn chỉnh"));
                Assert.That(reloaded.CurrentCompletion.PhotoAttachmentIds, Contains.Item(photo2Id));

                // History Completion (Round 1)
                Assert.That(reloaded.CompletionHistory, Has.Count.EqualTo(1));
                var hist = reloaded.CompletionHistory[0];
                Assert.That(hist.CompletedByWorkerId, Is.EqualTo(workerId));
                Assert.That(hist.CompletedAt, Is.EqualTo(_now.AddHours(4)));
                Assert.That(hist.CompletionNotes, Is.EqualTo("Hoàn thành lần 1"));
                Assert.That(hist.ReworkReason, Is.EqualTo("Cần cắt tỉa kỹ hơn ở tán ngoài"));
                Assert.That(hist.ReworkRequestedByUserId, Is.EqualTo(ownerUserId));
                Assert.That(hist.ReworkRequestedAt, Is.EqualTo(_now.AddHours(5)));
                Assert.That(hist.PhotoAttachmentIds, Contains.Item(photo1Id));

                // Verify resource cost basis locked and own reservation cleared to 0
                var matRes = reloaded.Resources.First(r => r.InventoryItemId == materialId);
                Assert.That(matRes.ActualQuantityUsed, Is.EqualTo(15m));
                Assert.That(matRes.CostBasisAtPosting, Is.GreaterThan(0m));
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(0m), "R2/R3: ReservedQuantity must be 0 after verification.");

                var toolRes = reloaded.Resources.First(r => r.InventoryItemId == toolId);
                Assert.That(toolRes.ReturnedQuantity, Is.EqualTo(1m));
                Assert.That(toolRes.DamagedQuantity, Is.EqualTo(0m));
                Assert.That(toolRes.LostQuantity, Is.EqualTo(0m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(0m), "R2/R3: ReservedQuantity must be 0 after verification.");
            });

            // Verify global inventory after reconciliation
            var reloadedMat = await readDb.InventoryItems.FindAsync(materialId);
            var reloadedTool = await readDb.InventoryItems.FindAsync(toolId);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedMat!.OnHandQuantity, Is.EqualTo(85m));
                Assert.That(reloadedMat.ReservedQuantity, Is.EqualTo(0m));
                Assert.That(reloadedMat.MaterialAvailableQuantity, Is.EqualTo(85m));
                Assert.That(reloadedMat.AvailableQuantity, Is.EqualTo(0m));

                Assert.That(reloadedTool!.AvailableQuantity, Is.EqualTo(5m));
                Assert.That(reloadedTool.ReservedQuantity, Is.EqualTo(0m));
            });
        }
    }

    // =========================================================================
    // Group 5: 100% Foreign Keys Indexed & No Cascade Cycles (Error 1785)
    // =========================================================================
    [Test]
    public async Task Group5_ForeignKeys_MustBeIndexedAndFreeOfCascadeCycles()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // SQL Server query to verify all foreign key columns have covering indexes
        var unindexedFks = await db.Database.SqlQueryRaw<string>(@"
            SELECT DISTINCT fk.name AS FkName
            FROM sys.foreign_keys fk
            WHERE NOT EXISTS (
                SELECT 1
                FROM sys.indexes i
                WHERE i.object_id = fk.parent_object_id
                  AND i.is_disabled = 0
                  AND i.is_hypothetical = 0
                  AND NOT EXISTS (
                      SELECT 1
                      FROM sys.foreign_key_columns fkc
                      WHERE fkc.constraint_object_id = fk.object_id
                        AND NOT EXISTS (
                            SELECT 1
                            FROM sys.index_columns ic
                            WHERE ic.object_id = i.object_id
                              AND ic.index_id = i.index_id
                              AND ic.column_id = fkc.parent_column_id
                              AND ic.key_ordinal = fkc.constraint_column_id
                        )
                  )
            )").ToListAsync();

        Assert.That(unindexedFks, Is.Empty,
            $"All foreign keys must have a supporting index on leading column. Unindexed: {string.Join(", ", unindexedFks)}");
    }

    // =========================================================================
    // Group 6: Migration Cleanliness / Model Drift = False
    // =========================================================================
    [Test]
    public void Group6_ModelSnapshot_ShouldHaveNoPendingModelChanges()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        var snapshot = migrationsAssembly.ModelSnapshot;

        Assert.That(snapshot, Is.Not.Null, "ApplicationDbContextModelSnapshot must exist.");

        var hasPendingChanges = db.Database.HasPendingModelChanges();

        Assert.That(hasPendingChanges, Is.False, "There must be no model drift between DbContext model and ModelSnapshot.");
    }

    [Test]
    public async Task FilteredUniqueIndex_WorkerPhone_EnforcesUniquenessWithinOrchard()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vườn Worker Test", "Tiền Giang", 5000m);
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        await db.SaveChangesAsync();

        var worker1 = Worker.Create(orchard.Id, "Nguyễn Văn X", "0909999999", _now).Value;
        var worker2 = Worker.Create(orchard.Id, "Lê Văn Y", "0909999999", _now).Value;

        await db.Workers.AddAsync(worker1);
        await db.Workers.AddAsync(worker2);

        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        var sqlEx = (SqlException)ex.InnerException!;
        Assert.That(sqlEx.Number, Is.EqualTo(2601).Or.EqualTo(2627));
    }
}
