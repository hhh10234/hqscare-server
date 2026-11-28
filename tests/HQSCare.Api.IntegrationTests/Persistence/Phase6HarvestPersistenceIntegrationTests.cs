using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.ValueObjects;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

/// <summary>
/// Section 5.3 6-Group SQL Persistence and Section 7.3 Integration Test Fixture for Batch 6 (Harvest, Revenue and Summaries).
/// Written during offline phase, pending live execution in Section 5.3 runtime verification phase.
/// COMPILE-ONLY during offline review: DO NOT execute against database.
/// </summary>
[TestFixture]
public class Phase6HarvestPersistenceIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private static readonly DateOnly _today = new(2026, 10, 26);
    private static readonly DateTimeOffset _now = new(2026, 10, 26, 8, 0, 0, TimeSpan.FromHours(7));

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

    public static async Task ResetAndMigrateToAsync(ApplicationDbContext db, string? targetMigration = null)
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

    // =========================================================================
    // SPEC 7.3.1 - CRUD, Constraints & Entity Integrity Tests for Batch 6
    // =========================================================================

    [Test]
    public async Task Phase6_RoundTrip_CRUD()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        // 1. Seed baseline prerequisite entities via raw SQL
        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (@p0, 'ORC-001', N'Vườn Mẫu', N'Bến Tre', 5000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name)
              VALUES (NEWID(), 'FT-01', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT @p1, Id, 'VAR-01', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-01';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              VALUES (@p2, @p0, 'Z-01', N'Khu 1', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326));
              INSERT INTO Units (Id, Code, Name, Description, Status)
              VALUES (@p3, 'KG-RT', N'Kilogram', N'Đơn vị đo khối lượng', 'Active');
              INSERT INTO Users (Id, Username, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
              VALUES (@p4, 'testuser', 'user@test.com', 'pwd_hash', N'Nguyễn Văn A', 'OrchardOwner', 1, 0, @p5);
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              VALUES (NEWID(), @p0, @p1, '2026-01-01', 1, 1);
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), Id, 1, N'Giai đoạn thu hoạch' FROM VarietyLifecycles WHERE MemberOrchardId = @p0;
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Giai đoạn mùa 1' FROM LifecycleStages ls JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id WHERE vl.MemberOrchardId = @p0;
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT @p6, @p2, @p1, N'Vụ Mùa 2026', @p7, NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM VarietyLifecycles vl
              JOIN LifecycleStages ls ON ls.VarietyLifecycleId = vl.Id
              JOIN SeasonalStages ss ON ss.LifecycleStageId = ls.Id
              WHERE vl.MemberOrchardId = @p0;",
            orchardId, varietyId, zoneId, unitId, userId, _now, seasonId, _today);

        var loadedSeason = await db.CropSeasons.Include(s => s.Zone).FirstAsync(s => s.Id == seasonId);

        // 2. Create HarvestGrade
        var gradeResult = HarvestGrade.Create(orchardId, varietyId, "Hạng 1", 1, "Loại xuất khẩu");
        Assert.That(gradeResult.IsSuccess, Is.True);
        var grade = gradeResult.Value;
        db.HarvestGrades.Add(grade);
        await db.SaveChangesAsync();

        // 3. Create HarvestRecord with child HarvestGradeQuantity
        var recordResult = HarvestRecord.Create(
            seasonId,
            zoneId,
            unitId,
            "KG",
            _today,
            150.0000m,
            loadedSeason,
            estimatedDiscardedQuantity: 10.0000m,
            gradeBreakdowns: [(grade, 120.0000m)]);
        Assert.That(recordResult.IsSuccess, Is.True);
        var record = recordResult.Value;
        db.HarvestRecords.Add(record);
        await db.SaveChangesAsync();

        // 4. Create RevenueTransaction
        var revenueResult = RevenueTransaction.Create(
            seasonId,
            zoneId,
            RevenueSource.DirectWholesale,
            5000000.00m,
            _today,
            loadedSeason,
            quantity: 120.0000m,
            harvestGradeId: grade.Id,
            unitPrice: 40000.00m,
            reference: "HD-001",
            note: "Bán buôn đợt 1",
            harvestGrade: grade);
        Assert.That(revenueResult.IsSuccess, Is.True);
        var revenue = revenueResult.Value;
        db.RevenueTransactions.Add(revenue);
        await db.SaveChangesAsync();

        // 5. Create SeasonProductionSummary with child SeasonProductionSummaryGrades
        var summaryResult = SeasonProductionSummary.Create(
            seasonId,
            150.0000m,
            _today,
            _now,
            userId,
            summaryGrades: [(grade.Id, grade.GradeName, 120.0000m)],
            hasHarvestRecords: true);
        Assert.That(summaryResult.IsSuccess, Is.True);
        var summary = summaryResult.Value;
        db.SeasonProductionSummaries.Add(summary);
        await db.SaveChangesAsync();

        // 6. Query and assert round-trip graph integrity across all six Batch 6 entities
        db.ChangeTracker.Clear();

        // 6.1 Reload HarvestGrade
        var queriedGrade = await db.HarvestGrades.FindAsync(grade.Id);
        Assert.That(queriedGrade, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(queriedGrade!.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(queriedGrade.VarietyId, Is.EqualTo(varietyId));
            Assert.That(queriedGrade.GradeName, Is.EqualTo("Hạng 1"));
            Assert.That(queriedGrade.GradeOrder, Is.EqualTo(1));
            Assert.That(queriedGrade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });

        // 6.2 Reload HarvestRecord and 6.3 HarvestGradeQuantity
        var queriedRecord = await db.HarvestRecords
            .Include(r => r.GradeQuantities)
            .FirstOrDefaultAsync(r => r.Id == record.Id);

        Assert.That(queriedRecord, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(queriedRecord!.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(queriedRecord.ZoneId, Is.EqualTo(zoneId));
            Assert.That(queriedRecord.MeasurementUnitId, Is.EqualTo(unitId));
            Assert.That(queriedRecord.EnteredQuantity, Is.EqualTo(150.0000m));
            Assert.That(queriedRecord.TotalHarvestedQuantity, Is.EqualTo(150.0000m));
            Assert.That(queriedRecord.EstimatedDiscardedQuantity, Is.EqualTo(10.0000m));
            Assert.That(queriedRecord.HarvestDate, Is.EqualTo(_today));
            Assert.That(queriedRecord.GradeQuantities, Has.Count.EqualTo(1));

            var queriedHgq = queriedRecord.GradeQuantities.First();
            Assert.That(queriedHgq.HarvestRecordId, Is.EqualTo(record.Id));
            Assert.That(queriedHgq.HarvestGradeId, Is.EqualTo(grade.Id));
            Assert.That(queriedHgq.Quantity, Is.EqualTo(120.0000m));
        });

        // 6.4 Reload RevenueTransaction
        var queriedRevenue = await db.RevenueTransactions.FindAsync(revenue.Id);
        Assert.That(queriedRevenue, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(queriedRevenue!.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(queriedRevenue.ZoneId, Is.EqualTo(zoneId));
            Assert.That(queriedRevenue.HarvestGradeId, Is.EqualTo(grade.Id));
            Assert.That(queriedRevenue.Source, Is.EqualTo(RevenueSource.DirectWholesale));
            Assert.That(queriedRevenue.Amount, Is.EqualTo(5000000.00m));
            Assert.That(queriedRevenue.Quantity, Is.EqualTo(120.0000m));
            Assert.That(queriedRevenue.UnitPrice, Is.EqualTo(40000.00m));
            Assert.That(queriedRevenue.Reference, Is.EqualTo("HD-001"));
            Assert.That(queriedRevenue.Note, Is.EqualTo("Bán buôn đợt 1"));
            Assert.That(queriedRevenue.TransactionDate, Is.EqualTo(_today));
        });

        // 6.5 Reload SeasonProductionSummary and 6.6 SeasonProductionSummaryGrades
        var queriedSummary = await db.SeasonProductionSummaries
            .Include(s => s.SummaryGrades)
            .FirstOrDefaultAsync(s => s.Id == summary.Id);
        Assert.That(queriedSummary, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(queriedSummary!.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(queriedSummary.TotalYield, Is.EqualTo(150.0000m));
            Assert.That(queriedSummary.PublicationDate, Is.EqualTo(_today));
            Assert.That(queriedSummary.PublishedAt, Is.EqualTo(_now));
            Assert.That(queriedSummary.PublishedByUserId, Is.EqualTo(userId));
            Assert.That(queriedSummary.IsPublished, Is.True);
            Assert.That(queriedSummary.SummaryGrades, Has.Count.EqualTo(1));

            var queriedSummaryGrade = queriedSummary.SummaryGrades.First();
            Assert.That(queriedSummaryGrade.SeasonProductionSummaryId, Is.EqualTo(summary.Id));
            Assert.That(queriedSummaryGrade.HarvestGradeId, Is.EqualTo(grade.Id));
            Assert.That(queriedSummaryGrade.GradeName, Is.EqualTo(grade.GradeName));
            Assert.That(queriedSummaryGrade.Quantity, Is.EqualTo(120.0000m));
        });

        // 7. Verify Correction update
        var correctResult = queriedRecord!.Correct(
            unitId,
            "KG",
            160.0000m,
            estimatedDiscardedQuantity: 10.0000m,
            gradeBreakdowns: [(grade, 130.0000m)],
            correctionReason: "Điều chỉnh cân lại thực tế",
            cropSeason: loadedSeason);

        Assert.That(correctResult.IsSuccess, Is.True);
        await db.SaveChangesAsync();

        db.ChangeTracker.Clear();
        var reQueriedRecord = await db.HarvestRecords.FindAsync(record.Id);
        Assert.That(reQueriedRecord!.TotalHarvestedQuantity, Is.EqualTo(160.0000m));

        // 8. Delete RevenueTransaction
        var revenueToDelete = await db.RevenueTransactions.FindAsync(revenue.Id);
        db.RevenueTransactions.Remove(revenueToDelete!);
        await db.SaveChangesAsync();

        Assert.That(await db.RevenueTransactions.FindAsync(revenue.Id), Is.Null);
    }

    [Test]
    public async Task Phase6_CompositeUnique_HarvestGrades()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (@p0, 'ORC-UQ1', N'Vườn UQ', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-UQ1', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT @p1, Id, 'VAR-UQ1', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-UQ1';",
            orchardId, varietyId);

        var grade1 = HarvestGrade.Create(orchardId, varietyId, "Loại Đặc Biệt", 1).Value;
        var grade2 = HarvestGrade.Create(orchardId, varietyId, "Loại Đặc Biệt", 2).Value;

        db.HarvestGrades.Add(grade1);
        await db.SaveChangesAsync();

        db.HarvestGrades.Add(grade2);
        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        Assert.That(ex.InnerException!.Message, Does.Contain("UQ_HarvestGrades_Orchard_Variety_Name"));
    }

    [Test]
    public async Task Phase6_CompositeUnique_HarvestGradeQuantities()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var recordId = Guid.NewGuid();
        var gradeId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (NEWID(), 'ORC-UQ2', N'Vườn UQ2', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-UQ2', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT NEWID(), Id, 'VAR-UQ2', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-UQ2';
              INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
              SELECT @p0, o.Id, v.Id, N'Hạng UQ', 1, 'Active'
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-UQ2' AND v.Code = 'VAR-UQ2';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              SELECT NEWID(), Id, 'Z-UQ2', N'Khu UQ2', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326)
              FROM MemberOrchards WHERE OrchardCode = 'ORC-UQ2';
              INSERT INTO Units (Id, Code, Name, Description, Status) VALUES (NEWID(), 'KG-UQ2', N'Kilogram', N'kg', 'Active');
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              SELECT NEWID(), o.Id, v.Id, '2026-01-01', 1, 1
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-UQ2' AND v.Code = 'VAR-UQ2';
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), vl.Id, 1, N'Giai đoạn UQ2' FROM VarietyLifecycles vl
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-UQ2';
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa UQ2' FROM LifecycleStages ls
              JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-UQ2';
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT NEWID(), z.Id, v.Id, N'Vụ UQ2', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM Zones z, Varieties v, VarietyLifecycles vl, LifecycleStages ls, SeasonalStages ss
              WHERE z.ZoneCode = 'Z-UQ2' AND v.Code = 'VAR-UQ2' AND vl.VarietyId = v.Id AND ls.VarietyLifecycleId = vl.Id AND ss.LifecycleStageId = ls.Id;
              INSERT INTO HarvestRecords (Id, CropSeasonId, ZoneId, MeasurementUnitId, HarvestDate, EnteredQuantity, TotalHarvestedQuantity)
              SELECT @p1, cs.Id, cs.ZoneId, u.Id, '2026-10-26', 100.0000, 100.0000
              FROM CropSeasons cs, Units u WHERE cs.SeasonName = N'Vụ UQ2' AND u.Code = 'KG-UQ2';",
            gradeId, recordId);

        var child1Result = HarvestGradeQuantity.Create(recordId, gradeId, 50.0000m);
        Assert.That(child1Result.IsSuccess, Is.True);
        var child1 = child1Result.Value;

        var child2Result = HarvestGradeQuantity.Create(recordId, gradeId, 50.0000m);
        Assert.That(child2Result.IsSuccess, Is.True);
        var child2 = child2Result.Value;

        db.HarvestGradeQuantities.Add(child1);
        await db.SaveChangesAsync();

        db.HarvestGradeQuantities.Add(child2);
        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        Assert.That(ex.InnerException!.Message, Does.Contain("UQ_HarvestGradeQuantities_Record_Grade"));
    }

    [Test]
    public async Task Phase6_CompositeUnique_SeasonProductionSummaries()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var seasonId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (NEWID(), 'ORC-UQ3', N'Vườn UQ3', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-UQ3', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT NEWID(), Id, 'VAR-UQ3', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-UQ3';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              SELECT NEWID(), Id, 'Z-UQ3', N'Khu UQ3', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326)
              FROM MemberOrchards WHERE OrchardCode = 'ORC-UQ3';
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              SELECT NEWID(), o.Id, v.Id, '2026-01-01', 1, 1
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-UQ3' AND v.Code = 'VAR-UQ3';
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), vl.Id, 1, N'Giai đoạn UQ3' FROM VarietyLifecycles vl
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-UQ3';
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa UQ3' FROM LifecycleStages ls
              JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-UQ3';
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT @p0, z.Id, v.Id, N'Vụ UQ3', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM Zones z, Varieties v, VarietyLifecycles vl, LifecycleStages ls, SeasonalStages ss
              WHERE z.ZoneCode = 'Z-UQ3' AND v.Code = 'VAR-UQ3' AND vl.VarietyId = v.Id AND ls.VarietyLifecycleId = vl.Id AND ss.LifecycleStageId = ls.Id;
              INSERT INTO Users (Id, Username, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
              VALUES (@p1, 'user_uq3', 'user_uq3@test.com', 'pwd_hash', N'User UQ3', 'OrchardOwner', 1, 0, @p2);",
            seasonId, userId, _now);

        var summary1 = SeasonProductionSummary.Create(seasonId, 100.0000m, _today, _now, userId, [], true).Value;
        var summary2 = SeasonProductionSummary.Create(seasonId, 120.0000m, _today, _now, userId, [], true).Value;

        db.SeasonProductionSummaries.Add(summary1);
        await db.SaveChangesAsync();

        db.SeasonProductionSummaries.Add(summary2);
        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        Assert.That(ex.InnerException!.Message, Does.Contain("UQ_SeasonProductionSummaries_CropSeason"));
    }

    [Test]
    public async Task Phase6_CompositeUnique_SummaryGrades()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var summaryId = Guid.NewGuid();
        var gradeId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (NEWID(), 'ORC-UQ4', N'Vườn UQ4', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-UQ4', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT NEWID(), Id, 'VAR-UQ4', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-UQ4';
              INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
              SELECT @p0, o.Id, v.Id, N'Hạng UQ4', 1, 'Active'
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-UQ4' AND v.Code = 'VAR-UQ4';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              SELECT NEWID(), Id, 'Z-UQ4', N'Khu UQ4', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326)
              FROM MemberOrchards WHERE OrchardCode = 'ORC-UQ4';
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              SELECT NEWID(), o.Id, v.Id, '2026-01-01', 1, 1
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-UQ4' AND v.Code = 'VAR-UQ4';
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), vl.Id, 1, N'Giai đoạn UQ4' FROM VarietyLifecycles vl
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-UQ4';
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa UQ4' FROM LifecycleStages ls
              JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-UQ4';
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT NEWID(), z.Id, v.Id, N'Vụ UQ4', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM Zones z, Varieties v, VarietyLifecycles vl, LifecycleStages ls, SeasonalStages ss
              WHERE z.ZoneCode = 'Z-UQ4' AND v.Code = 'VAR-UQ4' AND vl.VarietyId = v.Id AND ls.VarietyLifecycleId = vl.Id AND ss.LifecycleStageId = ls.Id;
              INSERT INTO Users (Id, Username, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
              VALUES (NEWID(), 'user_uq4', 'user_uq4@test.com', 'pwd_hash', N'User UQ4', 'OrchardOwner', 1, 0, '2026-10-26');
              INSERT INTO SeasonProductionSummaries (Id, CropSeasonId, TotalYield, PublicationDate, PublishedAt, PublishedByUserId, IsPublished)
              SELECT @p1, cs.Id, 100.0000, '2026-10-26', SYSDATETIMEOFFSET(), u.Id, 1
              FROM CropSeasons cs, Users u WHERE cs.SeasonName = N'Vụ UQ4' AND u.Username = 'user_uq4';",
            gradeId, summaryId);

        var child1 = SeasonProductionSummaryGrades.Create(summaryId, gradeId, "Hạng A", 50.0000m).Value;
        var child2 = SeasonProductionSummaryGrades.Create(summaryId, gradeId, "Hạng A", 50.0000m).Value;

        db.SeasonProductionSummaryGrades.Add(child1);
        await db.SaveChangesAsync();

        db.SeasonProductionSummaryGrades.Add(child2);
        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        Assert.That(ex.InnerException!.Message, Does.Contain("UQ_SeasonProductionSummaryGrades_Summary_Grade"));
    }

    [Test]
    public async Task Phase6_CheckConstraints()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. CHK_HarvestRecords_EnteredQuantity
        var exEnteredQty = Assert.ThrowsAsync<SqlException>(async () =>
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO HarvestRecords (Id, CropSeasonId, ZoneId, MeasurementUnitId, HarvestDate, EnteredQuantity, TotalHarvestedQuantity)
                  VALUES (NEWID(), NEWID(), NEWID(), NEWID(), '2026-10-26', -1.0000, 100.0000);"));
        Assert.That(exEnteredQty!.Message, Does.Contain("CHK_HarvestRecords_EnteredQuantity"));

        // 2. CHK_RevenueTransactions_Amount
        var exAmount = Assert.ThrowsAsync<SqlException>(async () =>
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO RevenueTransactions (Id, CropSeasonId, ZoneId, Source, Amount, TransactionDate)
                  VALUES (NEWID(), NEWID(), NEWID(), 'DirectWholesale', 0.00, '2026-10-26');"));
        Assert.That(exAmount!.Message, Does.Contain("CHK_RevenueTransactions_Amount"));

        // 3. CHK_HarvestGrades_Status
        var exStatus = Assert.ThrowsAsync<SqlException>(async () =>
            await db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
                  VALUES (NEWID(), NEWID(), NEWID(), 'Grade Invalid', 1, 'Archived');"));
        Assert.That(exStatus!.Message, Does.Contain("CHK_HarvestGrades_Status"));
    }

    [Test]
    public async Task Phase6_CascadeDeletion_HarvestRecords()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var recordId = Guid.NewGuid();
        var gradeId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (NEWID(), 'ORC-CAS1', N'Vườn Cas1', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-CAS1', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT NEWID(), Id, 'VAR-CAS1', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-CAS1';
              INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
              SELECT @p0, o.Id, v.Id, N'Hạng Cas1', 1, 'Active'
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-CAS1' AND v.Code = 'VAR-CAS1';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              SELECT NEWID(), Id, 'Z-CAS1', N'Khu Cas1', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326)
              FROM MemberOrchards WHERE OrchardCode = 'ORC-CAS1';
              INSERT INTO Units (Id, Code, Name, Description, Status) VALUES (NEWID(), 'KG-CAS1', N'Kilogram', N'kg', 'Active');
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              SELECT NEWID(), o.Id, v.Id, '2026-01-01', 1, 1
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-CAS1' AND v.Code = 'VAR-CAS1';
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), vl.Id, 1, N'Giai đoạn Cas1' FROM VarietyLifecycles vl
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-CAS1';
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa Cas1' FROM LifecycleStages ls
              JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-CAS1';
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT NEWID(), z.Id, v.Id, N'Vụ Cas1', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM Zones z, Varieties v, VarietyLifecycles vl, LifecycleStages ls, SeasonalStages ss
              WHERE z.ZoneCode = 'Z-CAS1' AND v.Code = 'VAR-CAS1' AND vl.VarietyId = v.Id AND ls.VarietyLifecycleId = vl.Id AND ss.LifecycleStageId = ls.Id;
              INSERT INTO HarvestRecords (Id, CropSeasonId, ZoneId, MeasurementUnitId, HarvestDate, EnteredQuantity, TotalHarvestedQuantity)
              SELECT @p1, cs.Id, cs.ZoneId, u.Id, '2026-10-26', 100.0000, 100.0000
              FROM CropSeasons cs, Units u WHERE cs.SeasonName = N'Vụ Cas1' AND u.Code = 'KG-CAS1';
              INSERT INTO HarvestGradeQuantities (Id, HarvestRecordId, HarvestGradeId, Quantity)
              VALUES (NEWID(), @p1, @p0, 80.0000);",
            gradeId, recordId);

        var record = await db.HarvestRecords.FindAsync(recordId);
        Assert.That(record, Is.Not.Null);

        db.HarvestRecords.Remove(record!);
        await db.SaveChangesAsync();

        var childCount = await db.HarvestGradeQuantities.CountAsync(g => g.HarvestRecordId == recordId);
        Assert.That(childCount, Is.EqualTo(0), "HarvestGradeQuantities must be deleted via Cascade.");
    }

    [Test]
    public async Task Phase6_CascadeDeletion_SeasonSummaries()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var summaryId = Guid.NewGuid();
        var gradeId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (NEWID(), 'ORC-CAS2', N'Vườn Cas2', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-CAS2', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT NEWID(), Id, 'VAR-CAS2', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-CAS2';
              INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
              SELECT @p0, o.Id, v.Id, N'Hạng Cas2', 1, 'Active'
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-CAS2' AND v.Code = 'VAR-CAS2';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              SELECT NEWID(), Id, 'Z-CAS2', N'Khu Cas2', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326)
              FROM MemberOrchards WHERE OrchardCode = 'ORC-CAS2';
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              SELECT NEWID(), o.Id, v.Id, '2026-01-01', 1, 1
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-CAS2' AND v.Code = 'VAR-CAS2';
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), vl.Id, 1, N'Giai đoạn Cas2' FROM VarietyLifecycles vl
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-CAS2';
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa Cas2' FROM LifecycleStages ls
              JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-CAS2';
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT NEWID(), z.Id, v.Id, N'Vụ Cas2', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM Zones z, Varieties v, VarietyLifecycles vl, LifecycleStages ls, SeasonalStages ss
              WHERE z.ZoneCode = 'Z-CAS2' AND v.Code = 'VAR-CAS2' AND vl.VarietyId = v.Id AND ls.VarietyLifecycleId = vl.Id AND ss.LifecycleStageId = ls.Id;
              INSERT INTO Users (Id, Username, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
              VALUES (NEWID(), 'user_cas2', 'user_cas2@test.com', 'pwd_hash', N'User Cas2', 'OrchardOwner', 1, 0, '2026-10-26');
              INSERT INTO SeasonProductionSummaries (Id, CropSeasonId, TotalYield, PublicationDate, PublishedAt, PublishedByUserId, IsPublished)
              SELECT @p1, cs.Id, 100.0000, '2026-10-26', SYSDATETIMEOFFSET(), u.Id, 1
              FROM CropSeasons cs, Users u WHERE cs.SeasonName = N'Vụ Cas2' AND u.Username = 'user_cas2';
              INSERT INTO SeasonProductionSummaryGrades (Id, SeasonProductionSummaryId, HarvestGradeId, GradeName, Quantity)
              VALUES (NEWID(), @p1, @p0, N'Hạng Cas2', 75.0000);",
            gradeId, summaryId);

        var summary = await db.SeasonProductionSummaries.FindAsync(summaryId);
        Assert.That(summary, Is.Not.Null);

        db.SeasonProductionSummaries.Remove(summary!);
        await db.SaveChangesAsync();

        var childCount = await db.SeasonProductionSummaryGrades.CountAsync(g => g.SeasonProductionSummaryId == summaryId);
        Assert.That(childCount, Is.EqualTo(0), "SeasonProductionSummaryGrades must be deleted via Cascade.");
    }

    [Test]
    public async Task Phase6_RestrictDeletion_HarvestGrades()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var gradeId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (NEWID(), 'ORC-RES1', N'Vườn Res1', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-RES1', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT NEWID(), Id, 'VAR-RES1', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-RES1';
              INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
              SELECT @p0, o.Id, v.Id, N'Hạng Res1', 1, 'Active'
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-RES1' AND v.Code = 'VAR-RES1';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              SELECT NEWID(), Id, 'Z-RES1', N'Khu Res1', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326)
              FROM MemberOrchards WHERE OrchardCode = 'ORC-RES1';
              INSERT INTO Units (Id, Code, Name, Description, Status) VALUES (NEWID(), 'KG-RES1', N'Kilogram', N'kg', 'Active');
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              SELECT NEWID(), o.Id, v.Id, '2026-01-01', 1, 1
              FROM MemberOrchards o, Varieties v WHERE o.OrchardCode = 'ORC-RES1' AND v.Code = 'VAR-RES1';
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), vl.Id, 1, N'Giai đoạn Res1' FROM VarietyLifecycles vl
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-RES1';
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa Res1' FROM LifecycleStages ls
              JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id
              JOIN MemberOrchards o ON vl.MemberOrchardId = o.Id WHERE o.OrchardCode = 'ORC-RES1';
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT NEWID(), z.Id, v.Id, N'Vụ Res1', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM Zones z, Varieties v, VarietyLifecycles vl, LifecycleStages ls, SeasonalStages ss
              WHERE z.ZoneCode = 'Z-RES1' AND v.Code = 'VAR-RES1' AND vl.VarietyId = v.Id AND ls.VarietyLifecycleId = vl.Id AND ss.LifecycleStageId = ls.Id;
              INSERT INTO HarvestRecords (Id, CropSeasonId, ZoneId, MeasurementUnitId, HarvestDate, EnteredQuantity, TotalHarvestedQuantity)
              SELECT NEWID(), cs.Id, cs.ZoneId, u.Id, '2026-10-26', 100.0000, 100.0000
              FROM CropSeasons cs, Units u WHERE cs.SeasonName = N'Vụ Res1' AND u.Code = 'KG-RES1';
              INSERT INTO HarvestGradeQuantities (Id, HarvestRecordId, HarvestGradeId, Quantity)
              SELECT NEWID(), hr.Id, @p0, 50.0000 FROM HarvestRecords hr WHERE hr.EnteredQuantity = 100.0000;",
            gradeId);

        var grade = await db.HarvestGrades.FindAsync(gradeId);
        Assert.That(grade, Is.Not.Null);

        db.HarvestGrades.Remove(grade!);
        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        Assert.That(ex.InnerException!.Message, Does.Contain("FK_HarvestGradeQuantities_HarvestGrades_HarvestGradeId"));
    }

    [Test]
    public async Task Phase6_Audit_TransactionalRollback()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var recordId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var gradeId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (@p0, 'ORC-AUD1', N'Vườn Aud1', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-AUD1', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT @p1, Id, 'VAR-AUD1', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-AUD1';
              INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
              VALUES (@p2, @p0, @p1, N'Hạng Aud1', 1, 'Active');
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              VALUES (@p3, @p0, 'Z-AUD1', N'Khu Aud1', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326));
              INSERT INTO Units (Id, Code, Name, Description, Status) VALUES (@p4, 'KG-AUD1', N'Kilogram', N'kg', 'Active');
              INSERT INTO Users (Id, Username, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
              VALUES (@p5, 'user_aud1', 'user_aud1@test.com', 'pwd_hash', N'Auditor User', 'OrchardOwner', 1, 0, @p6);
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              VALUES (NEWID(), @p0, @p1, '2026-01-01', 1, 1);
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), Id, 1, N'Giai đoạn Aud1' FROM VarietyLifecycles WHERE MemberOrchardId = @p0;
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa Aud1' FROM LifecycleStages ls JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id WHERE vl.MemberOrchardId = @p0;
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT @p7, @p3, @p1, N'Vụ Aud1', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM VarietyLifecycles vl
              JOIN LifecycleStages ls ON ls.VarietyLifecycleId = vl.Id
              JOIN SeasonalStages ss ON ss.LifecycleStageId = ls.Id
              WHERE vl.MemberOrchardId = @p0;
              INSERT INTO HarvestRecords (Id, CropSeasonId, ZoneId, MeasurementUnitId, HarvestDate, EnteredQuantity, TotalHarvestedQuantity)
              VALUES (@p8, @p7, @p3, @p4, '2026-10-26', 100.0000, 100.0000);
              INSERT INTO HarvestGradeQuantities (Id, HarvestRecordId, HarvestGradeId, Quantity)
              VALUES (NEWID(), @p8, @p2, 80.0000);",
            orchardId, varietyId, gradeId, zoneId, unitId, userId, _now, seasonId, recordId);

        var loadedSeason = await db.CropSeasons.Include(s => s.Zone).FirstAsync(s => s.Id == seasonId);
        var loadedGrade = await db.HarvestGrades.FirstAsync(g => g.Id == gradeId);
        var loadedRecord = await db.HarvestRecords.Include(r => r.GradeQuantities).FirstAsync(r => r.Id == recordId);

        // ---------------------------------------------------------------------
        // Branch 1: Successful update with structured root + child ChangeHistory audit snapshot
        // ---------------------------------------------------------------------
        HarvestRecordCorrectionSnapshot snapshot;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var correctResult = loadedRecord.Correct(
                unitId,
                HarvestMassUnit.KgCode,
                120.0000m,
                null,
                [(loadedGrade, 100.0000m)],
                "Cập nhật sản lượng đợt 1",
                loadedSeason);
            Assert.That(correctResult.IsSuccess, Is.True);
            snapshot = correctResult.Value;

            var oldPayload = new
            {
                Scalars = snapshot.OldScalars,
                Grades = snapshot.ModifiedGrades.Select(g => new { g.HarvestGradeId, Quantity = g.OldQuantity }).ToList()
            };
            var newPayload = new
            {
                Scalars = snapshot.NewScalars,
                Grades = snapshot.ModifiedGrades.Select(g => new { g.HarvestGradeId, Quantity = g.NewQuantity }).ToList()
            };

            var audit = ChangeHistory.Create(
                nameof(HarvestRecord),
                loadedRecord.Id,
                "Update",
                "TotalHarvestedQuantity,GradeQuantities",
                JsonSerializer.Serialize(oldPayload),
                JsonSerializer.Serialize(newPayload),
                snapshot.CorrectionReason,
                userId,
                ActorType.User,
                _now);
            db.ChangeHistories.Add(audit);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        db.ChangeTracker.Clear();
        var committedRecord = await db.HarvestRecords
            .Include(r => r.GradeQuantities)
            .FirstAsync(r => r.Id == recordId);
        Assert.That(committedRecord.TotalHarvestedQuantity, Is.EqualTo(120.0000m), "HarvestRecord must be updated on commit.");
        Assert.That(committedRecord.GradeQuantities.First().Quantity, Is.EqualTo(100.0000m));

        var auditRecord = await db.ChangeHistories.FirstOrDefaultAsync(c => c.EntityId == recordId);
        Assert.That(auditRecord, Is.Not.Null, "ChangeHistory must be persisted on commit.");
        Assert.Multiple(() =>
        {
            Assert.That(auditRecord!.Action, Is.EqualTo("Update"));
            Assert.That(auditRecord.ChangedBy, Is.EqualTo(userId));
            Assert.That(auditRecord.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(auditRecord.Reason, Is.EqualTo(snapshot.CorrectionReason));

            using var oldDoc = JsonDocument.Parse(auditRecord.OldValues!);
            using var newDoc = JsonDocument.Parse(auditRecord.NewValues!);

            var oldScalars = oldDoc.RootElement.GetProperty("Scalars");
            Assert.That(oldScalars.GetProperty("TotalHarvestedQuantity").GetDecimal(), Is.EqualTo(100.0000m));
            var oldGrades = oldDoc.RootElement.GetProperty("Grades");
            Assert.That(oldGrades[0].GetProperty("HarvestGradeId").GetGuid(), Is.EqualTo(loadedGrade.Id));
            Assert.That(oldGrades[0].GetProperty("Quantity").GetDecimal(), Is.EqualTo(80.0000m));

            var newScalars = newDoc.RootElement.GetProperty("Scalars");
            Assert.That(newScalars.GetProperty("TotalHarvestedQuantity").GetDecimal(), Is.EqualTo(120.0000m));
            var newGrades = newDoc.RootElement.GetProperty("Grades");
            Assert.That(newGrades[0].GetProperty("HarvestGradeId").GetGuid(), Is.EqualTo(loadedGrade.Id));
            Assert.That(newGrades[0].GetProperty("Quantity").GetDecimal(), Is.EqualTo(100.0000m));
        });

        // ---------------------------------------------------------------------
        // Branch 2: Audit save failure leading to transaction rollback
        // ---------------------------------------------------------------------
        var preRollbackAuditCount = await db.ChangeHistories.CountAsync(c => c.EntityId == recordId);
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var correctResult = committedRecord.Correct(
                unitId,
                HarvestMassUnit.KgCode,
                150.0000m,
                null,
                [(loadedGrade, 130.0000m)],
                "Cập nhật thử nghiệm rollback",
                loadedSeason);
            Assert.That(correctResult.IsSuccess, Is.True);

            // Flush harvest record changes to the DB within transaction
            await db.SaveChangesAsync();

            // Attempt to persist audit with invalid action violating SQL Server CHECK constraint CK_ChangeHistories_Action
            var failingAudit = ChangeHistory.Create(
                nameof(HarvestRecord),
                recordId,
                "InvalidAction",
                "TotalHarvestedQuantity,GradeQuantities",
                null,
                null,
                "Cập nhật thử nghiệm rollback",
                userId,
                ActorType.User,
                _now);
            db.ChangeHistories.Add(failingAudit);

            var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
            Assert.That(ex, Is.Not.Null);

            // Rollback upon audit persistence error
            await tx.RollbackAsync();
        }

        db.ChangeTracker.Clear();
        var postRollbackRecord = await db.HarvestRecords
            .Include(r => r.GradeQuantities)
            .FirstAsync(r => r.Id == recordId);
        Assert.That(postRollbackRecord.TotalHarvestedQuantity, Is.EqualTo(120.0000m),
            "HarvestRecord must remain at pre-transaction value (120kg) when audit save fails and rolls back.");
        Assert.That(postRollbackRecord.GradeQuantities.First().Quantity, Is.EqualTo(100.0000m));

        var postRollbackAuditCount = await db.ChangeHistories.CountAsync(c => c.EntityId == recordId);
        Assert.That(postRollbackAuditCount, Is.EqualTo(preRollbackAuditCount),
            "No additional ChangeHistory record must be persisted after rollback.");
    }

    [Test]
    public async Task Phase6_OptimisticConcurrency()
    {
        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();
        var db1 = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var recordId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        await db1.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (@p0, 'ORC-OCC1', N'Vườn Occ1', N'Bến Tre', 1000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (NEWID(), 'FT-OCC1', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name)
              SELECT @p1, Id, 'VAR-OCC1', N'Bưởi Da Xanh' FROM FruitTypes WHERE Code = 'FT-OCC1';
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              SELECT @p2, Id, 'Z-OCC1', N'Khu Occ1', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326)
              FROM MemberOrchards WHERE OrchardCode = 'ORC-OCC1';
              INSERT INTO Units (Id, Code, Name, Description, Status) VALUES (@p3, 'KG-OCC1', N'Kilogram', N'kg', 'Active');
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, EffectiveDate, Version, IsCurrent)
              VALUES (NEWID(), @p0, @p1, '2026-01-01', 1, 1);
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              SELECT NEWID(), Id, 1, N'Giai đoạn Occ1' FROM VarietyLifecycles WHERE MemberOrchardId = @p0;
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              SELECT NEWID(), ls.Id, 1, N'Mùa Occ1' FROM LifecycleStages ls JOIN VarietyLifecycles vl ON ls.VarietyLifecycleId = vl.Id WHERE vl.MemberOrchardId = @p0;
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, SeasonName, StartDate, EndDate, Status, BaselineLifecycleId, CurrentLifecycleStageId, InitialSeasonalStageId)
              SELECT @p4, @p2, @p1, N'Vụ Occ1', '2026-10-01', NULL, 'Active', vl.Id, ls.Id, ss.Id
              FROM VarietyLifecycles vl
              JOIN LifecycleStages ls ON ls.VarietyLifecycleId = vl.Id
              JOIN SeasonalStages ss ON ss.LifecycleStageId = ls.Id
              WHERE vl.MemberOrchardId = @p0;
              INSERT INTO HarvestRecords (Id, CropSeasonId, ZoneId, MeasurementUnitId, HarvestDate, EnteredQuantity, TotalHarvestedQuantity)
              VALUES (@p5, @p4, @p2, @p3, '2026-10-26', 100.0000, 100.0000);",
            orchardId, varietyId, zoneId, unitId, seasonId, recordId);

        var season1 = await db1.CropSeasons.Include(s => s.Zone).FirstAsync(s => s.Id == seasonId);
        var season2 = await db2.CropSeasons.Include(s => s.Zone).FirstAsync(s => s.Id == seasonId);

        var r1 = await db1.HarvestRecords.FirstAsync(r => r.Id == recordId);
        var r2 = await db2.HarvestRecords.FirstAsync(r => r.Id == recordId);

        var res1 = r1.Correct(unitId, HarvestMassUnit.KgCode, 110.0000m, null, [], "Update từ user 1", season1);
        Assert.That(res1.IsSuccess, Is.True);

        var res2 = r2.Correct(unitId, HarvestMassUnit.KgCode, 120.0000m, null, [], "Update từ user 2", season2);
        Assert.That(res2.IsSuccess, Is.True);

        await db1.SaveChangesAsync();

        var ex = Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await db2.SaveChangesAsync());
        Assert.That(ex, Is.Not.Null);
    }

    // =========================================================================
    // SPEC 7.3.2 / Plan §5.3 - 6 Migration & Schema Integrity Verification Groups
    // =========================================================================

    [Test]
    public async Task Phase6_Migration_Group1_FreshDatabase()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Recreate fresh database by resetting all tables and applying full migration chain from scratch
        await ResetAndMigrateToAsync(db);

        var pendingMigrations = await db.Database.GetPendingMigrationsAsync();
        Assert.That(pendingMigrations, Is.Empty, "All migrations must be applied on fresh database.");

        var appliedMigrations = await db.Database.GetAppliedMigrationsAsync();
        Assert.Multiple(() =>
        {
            Assert.That(appliedMigrations, Contains.Item("20260922043905_InitialAuthAndUsers"));
            Assert.That(appliedMigrations, Contains.Item("20260929044954_RemoveRefreshTokenCreatedByIp"));
            Assert.That(appliedMigrations, Contains.Item("20261026142318_AddHarvestRevenueAndSummaries"),
                "Batch 6 migration AddHarvestRevenueAndSummaries must be applied in full fresh chain.");
        });
    }

    [Test]
    public async Task Phase6_Migration_Group2_UpgradePath()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Revert to initial Auth baseline (20260929044954_RemoveRefreshTokenCreatedByIp)
        await ResetAndMigrateToAsync(db, "20260929044954_RemoveRefreshTokenCreatedByIp");

        var userId = Guid.NewGuid();
        var email = $"auth_base_{Guid.NewGuid():N}@test.com";
        var tokenHash = $"hash_{Guid.NewGuid():N}";
        var sessionId = Guid.NewGuid();

        // 2. Seed Auth baseline data using exact schema of 20260929044954 (Role='Customer' which Phase1B migrates to 'OrchardOwner')
        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO Users (Id, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
              VALUES (@p0, @p1, 'pwd_hash', 'Baseline User', 'Customer', 1, 0, @p2);
              INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, SessionId)
              VALUES (@p3, @p0, @p4, @p5, @p2, @p6);",
            userId, email, _now, Guid.NewGuid(), tokenHash, _now.AddDays(7), sessionId);

        // 3. Migrate forward to intermediate checkpoint where Batches 1–5 exist (pre-Batch 6)
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261026014946_AddTaskResourceReservedQuantity");

        // 4. Seed Batches 1–5 baseline data and relationships at this schema checkpoint
        var orchardId = Guid.NewGuid();
        var fruitTypeId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var inventoryItemId = Guid.NewGuid();
        var expenseId = Guid.NewGuid();
        var lifecycleId = Guid.NewGuid();
        var lStageId = Guid.NewGuid();
        var sStageId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var careTaskId = Guid.NewGuid();
        var taskResourceId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, Status)
              VALUES (@p0, 'ORC-B15', N'Vườn B1-5', N'Đồng Nai', 2000.0000, 'Active');
              INSERT INTO FruitTypes (Id, Code, Name) VALUES (@p1, 'FT-B15', N'Fruit ' + CONVERT(nvarchar(36), NEWID()));
              INSERT INTO Varieties (Id, FruitTypeId, Code, Name) VALUES (@p2, @p1, 'VAR-B15', N'Ri6');
              INSERT INTO Units (Id, Code, Name, Description, Status) VALUES (@p3, 'KG-B15', N'Kilogram', N'kg', 'Active');
              INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
              VALUES (@p4, @p0, 'Z-B15', N'Khu B1-5', geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326));

              -- Batch 3: InventoryItems
              INSERT INTO InventoryItems (Id, MemberOrchardId, ItemType, ItemName, StockUnitId, ConversionFactor, OnHandQuantity, ReservedQuantity, AvailableQuantity, DamagedQuantity, LostQuantity, RetiredQuantity, Status)
              VALUES (@p5, @p0, 'ConsumableMaterial', N'Phân bón NPK 16-16-8', @p3, 1.0000, 50.1234, 10.0000, 40.1234, 0.0000, 0.0000, 0.0000, 'Active');

              -- Batch 4: VarietyLifecycles, Stages & CropSeasons
              INSERT INTO VarietyLifecycles (Id, MemberOrchardId, VarietyId, Version, EffectiveDate, IsCurrent)
              VALUES (@p7, @p0, @p2, 1, '2026-01-01', 1);
              INSERT INTO LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
              VALUES (@p8, @p7, 1, N'Kinh doanh');
              INSERT INTO SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
              VALUES (@p9, @p8, 1, N'Nuôi trái');
              INSERT INTO CropSeasons (Id, ZoneId, VarietyId, CurrentLifecycleStageId, BaselineLifecycleId, InitialSeasonalStageId, SeasonName, StartDate, Status)
              VALUES (@p10, @p4, @p2, @p8, @p7, @p9, N'Vụ B15 2026', '2026-01-01', 'Active');

              -- Batch 3: OperationalExpenses (linked to orchard, zone, season)
              INSERT INTO OperationalExpenses (Id, MemberOrchardId, ExpenseDate, Amount, Category, Note, RelatedZoneId, RelatedCropSeasonId)
              VALUES (@p6, @p0, '2026-01-15', 350000.75, 'EquipmentRental', N'Thuê máy bay xịt', @p4, @p10);

              -- Batch 5: CareTasks & TaskResources
              INSERT INTO CareTasks (Id, MemberOrchardId, CropSeasonId, TaskType, TargetScope, TargetZoneId, ExecutionDate, ExecutionMethod, Status, IsInvitationActive, CreatedAt)
              VALUES (@p11, @p0, @p10, 'RoutineCare', 'Zone', @p4, '2026-01-20', 'Personal', 'Scheduled', 0, @p13);
              INSERT INTO TaskResources (Id, CareTaskId, InventoryItemId, PlannedQuantity, ReservedQuantity)
              VALUES (@p12, @p11, @p5, 10.0000, 5.0000);",
            orchardId, fruitTypeId, varietyId, unitId, zoneId,
            inventoryItemId, expenseId, lifecycleId, lStageId, sStageId,
            seasonId, careTaskId, taskResourceId, _now);

        // 5. Migrate forward across all migrations to latest (Batch 6)
        await migrator.MigrateAsync();

        // 6. Verify baseline user, role evolution, username generation, and token continuity are fully preserved
        var loadedUser = await db.Users.Include(u => u.RefreshTokens).FirstOrDefaultAsync(u => u.Id == userId);
        Assert.That(loadedUser, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(loadedUser!.Email, Is.EqualTo(email));
            Assert.That(loadedUser.FullName, Is.EqualTo("Baseline User"));
            Assert.That(loadedUser.Role, Is.EqualTo(Roles.OrchardOwner), "Phase1B evolution must migrate Customer role to OrchardOwner.");
            Assert.That(loadedUser.Username, Is.Not.Null.And.Not.Empty, "Phase1B evolution must populate deterministic Username.");
            Assert.That(loadedUser.RefreshTokens, Has.Count.EqualTo(1));
            Assert.That(loadedUser.RefreshTokens.First().TokenHash, Is.EqualTo(tokenHash));
            Assert.That(loadedUser.RefreshTokens.First().SessionId, Is.EqualTo(sessionId));
        });

        // 7. Verify Batches 1–5 data and relationships are fully preserved after Batch 6 upgrade
        var loadedOrchard = await db.MemberOrchards.FindAsync(orchardId);
        var loadedVariety = await db.Varieties.Include(v => v.FruitType).FirstOrDefaultAsync(v => v.Id == varietyId);
        var loadedUnit = await db.Units.FindAsync(unitId);
        var loadedZone = await db.Zones.FindAsync(zoneId);
        var loadedInventoryItem = await db.InventoryItems.FindAsync(inventoryItemId);
        var loadedExpense = await db.OperationalExpenses.FindAsync(expenseId);
        var loadedSeason = await db.CropSeasons.Include(s => s.BaselineLifecycle).FirstOrDefaultAsync(s => s.Id == seasonId);
        var loadedCareTask = await db.CareTasks.Include(t => t.Resources).FirstOrDefaultAsync(t => t.Id == careTaskId);

        Assert.Multiple(() =>
        {
            // Batch 1–2: Master & Spatial
            Assert.That(loadedOrchard, Is.Not.Null, "MemberOrchards must be preserved after Batch 6 upgrade.");
            Assert.That(db.Entry(loadedOrchard!).Property<string>("OrchardCode").CurrentValue, Is.EqualTo("ORC-B15"));
            Assert.That(loadedOrchard!.OrchardName, Is.EqualTo("Vườn B1-5"));

            Assert.That(loadedVariety, Is.Not.Null, "Varieties must be preserved after Batch 6 upgrade.");
            Assert.That(db.Entry(loadedVariety!).Property<string>("Code").CurrentValue, Is.EqualTo("VAR-B15"));
            Assert.That(loadedVariety!.FruitType, Is.Not.Null);
            Assert.That(db.Entry(loadedVariety.FruitType!).Property<string>("Code").CurrentValue, Is.EqualTo("FT-B15"));

            Assert.That(loadedUnit, Is.Not.Null, "Units must be preserved after Batch 6 upgrade.");
            Assert.That(loadedUnit!.Code, Is.EqualTo("KG-B15"));

            Assert.That(loadedZone, Is.Not.Null, "Zones must be preserved after Batch 6 upgrade.");
            Assert.That(loadedZone!.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(db.Entry(loadedZone).Property<string>("ZoneCode").CurrentValue, Is.EqualTo("Z-B15"));

            // Batch 3: Inventory & Costing
            Assert.That(loadedInventoryItem, Is.Not.Null, "InventoryItems must be preserved after Batch 6 upgrade.");
            Assert.That(loadedInventoryItem!.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(loadedInventoryItem.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
            Assert.That(loadedInventoryItem.ItemName, Is.EqualTo("Phân bón NPK 16-16-8"));
            Assert.That(loadedInventoryItem.StockUnitId, Is.EqualTo(unitId));
            Assert.That(loadedInventoryItem.OnHandQuantity, Is.EqualTo(50.1234m));
            Assert.That(loadedInventoryItem.ReservedQuantity, Is.EqualTo(10.0000m));
            Assert.That(loadedInventoryItem.AvailableQuantity, Is.EqualTo(40.1234m));
            Assert.That(loadedInventoryItem.Status, Is.EqualTo(InventoryItemStatus.Active));

            Assert.That(loadedExpense, Is.Not.Null, "OperationalExpenses must be preserved after Batch 6 upgrade.");
            Assert.That(loadedExpense!.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(loadedExpense.Amount, Is.EqualTo(350000.75m));
            Assert.That(loadedExpense.Category, Is.EqualTo(ExpenseCategory.EquipmentRental));
            Assert.That(loadedExpense.RelatedZoneId, Is.EqualTo(zoneId));
            Assert.That(loadedExpense.RelatedCropSeasonId, Is.EqualTo(seasonId));

            // Batch 4: Lifecycles & CropSeasons
            Assert.That(loadedSeason, Is.Not.Null, "CropSeasons must be preserved after Batch 6 upgrade.");
            Assert.That(loadedSeason!.SeasonName, Is.EqualTo("Vụ B15 2026"));
            Assert.That(loadedSeason.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(loadedSeason.ZoneId, Is.EqualTo(zoneId));
            Assert.That(loadedSeason.VarietyId, Is.EqualTo(varietyId));
            Assert.That(loadedSeason.CurrentLifecycleStageId, Is.EqualTo(lStageId));
            Assert.That(loadedSeason.BaselineLifecycleId, Is.EqualTo(lifecycleId));
            Assert.That(loadedSeason.BaselineLifecycle, Is.Not.Null);

            // Batch 5: CareTasks & TaskResources
            Assert.That(loadedCareTask, Is.Not.Null, "CareTasks must be preserved after Batch 6 upgrade.");
            Assert.That(loadedCareTask!.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(loadedCareTask.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(loadedCareTask.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(loadedCareTask.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(loadedCareTask.TargetZoneId, Is.EqualTo(zoneId));
            Assert.That(loadedCareTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(loadedCareTask.Resources, Has.Count.EqualTo(1));

            var loadedResource = loadedCareTask.Resources.First();
            Assert.That(loadedResource.Id, Is.EqualTo(taskResourceId));
            Assert.That(loadedResource.InventoryItemId, Is.EqualTo(inventoryItemId));
            Assert.That(loadedResource.PlannedQuantity, Is.EqualTo(10.0000m));
            Assert.That(loadedResource.ReservedQuantity, Is.EqualTo(5.0000m));
        });
    }

    [Test]
    public void Phase6_Migration_Group3_NoCascadeCycles()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var allForeignKeys = db.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()).ToList();

        // 1. Strict Allowlist of all 26 legitimate CASCADE foreign keys (17 baseline + 2 Batch 6 + 7 Batch 7)
        string[] expectedCascadePairs =
        [
            "CampaignItem -> InputCampaign",
            "CareAction -> SeasonalStage",
            "CarePlanAdjustment -> SeasonalCarePlan",
            "CareTaskPlant -> CareTask",
            "CareTaskWorker -> CareTask",
            "ContractItem -> OutputContract",
            "CropSeasonStage -> CropSeason",
            "ExpectedCare -> CropSeasonStage",
            "FindingObservation -> Finding",
            "HarvestGradeQuantity -> HarvestRecord",
            "InputDemand -> CampaignItem",
            "InputHandoverLine -> InputHandover",
            "LifecycleStage -> VarietyLifecycle",
            "Notification -> User",
            "PlantPosition -> PlantingRow",
            "PlantingRow -> Zone",
            "ProgressUpdate -> CareTask",
            "RefreshToken -> User",
            "SeasonProductionSummaryGrades -> SeasonProductionSummary",
            "SeasonalCarePlan -> CropSeason",
            "SeasonalStage -> LifecycleStage",
            "StageReview -> CropSeasonStage",
            "SupplementaryRequest -> ContractItem",
            "SupplierDeliveryLine -> SupplierDelivery",
            "SupplyRequestItem -> OrchardSupplyRequest",
            "TaskResource -> CareTask"
        ];

        var actualCascadeFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.Cascade).ToList();
        var actualCascadePairs = actualCascadeFks
            .Select(fk => $"{fk.DeclaringEntityType.ClrType.Name} -> {fk.PrincipalEntityType.ClrType.Name}")
            .OrderBy(p => p)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(actualCascadeFks, Has.Count.EqualTo(26),
                "System must declare exactly 26 CASCADE foreign keys across the entire model (17 baseline + 2 Batch 6 + 7 Batch 7).");
            Assert.That(actualCascadePairs, Is.EqualTo(expectedCascadePairs.OrderBy(p => p).ToList()),
                "System CASCADE foreign keys must match the exact 26-pair allowlist.");

            // 2. Identity check: exactly two Batch 6 cascade foreign keys must be internal child-to-parent cascades
            Assert.That(actualCascadePairs, Does.Contain($"{nameof(HarvestGradeQuantity)} -> {nameof(HarvestRecord)}"),
                "Batch 6 must cascade delete HarvestGradeQuantity from HarvestRecord.");
            Assert.That(actualCascadePairs, Does.Contain($"{nameof(SeasonProductionSummaryGrades)} -> {nameof(SeasonProductionSummary)}"),
                "Batch 6 must cascade delete SeasonProductionSummaryGrades from SeasonProductionSummary.");

            // 3. Verify no cross-root foreign keys use Cascade delete
            var nonAllowlistCascades = allForeignKeys.Where(fk =>
                fk.DeleteBehavior == DeleteBehavior.Cascade &&
                !expectedCascadePairs.Contains($"{fk.DeclaringEntityType.ClrType.Name} -> {fk.PrincipalEntityType.ClrType.Name}")
            ).ToList();
            Assert.That(nonAllowlistCascades, Is.Empty,
                "No foreign key outside the 26-pair parent-child allowlist may use Cascade delete.");
        });
    }

    [Test]
    public void Phase6_Migration_Group4_AllFKsIndexed()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // System-wide scan: all foreign keys across the entire EF Core model without batch filtering
        var allForeignKeys = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .ToList();

        foreach (var fk in allForeignKeys)
        {
            var indexes = fk.DeclaringEntityType.GetIndexes().ToList();
            var keys = fk.DeclaringEntityType.GetKeys().ToList();
            var isIndexed = indexes.Any(idx =>
                                idx.Properties.Take(fk.Properties.Count).SequenceEqual(fk.Properties)) ||
                            keys.Any(key =>
                                key.Properties.Take(fk.Properties.Count).SequenceEqual(fk.Properties));

            Assert.That(isIndexed, Is.True,
                $"Foreign key '{fk.GetConstraintName()}' on entity '{fk.DeclaringEntityType.ClrType.Name}' ({string.Join(", ", fk.Properties.Select(p => p.Name))}) must have a covering index where FK columns are leading.");
        }
    }

    [Test]
    public async Task Phase6_Migration_Group5_NoPendingModelChanges()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var pendingMigrations = await db.Database.GetPendingMigrationsAsync();
        Assert.That(pendingMigrations, Is.Empty, "There must be no pending unapplied migrations.");

        var hasModelDifferences = db.Database.HasPendingModelChanges();
        Assert.That(hasModelDifferences, Is.False, "Model snapshot must match entity configurations 100% with no model drift.");
    }

    [Test]
    public async Task Phase6_Migration_Group6_AuthSchemaIntegrity()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Verify Users entity metadata structure & filtered indexes
        var userEntity = db.Model.FindEntityType(typeof(User));
        Assert.That(userEntity, Is.Not.Null, "Users entity must exist in model metadata.");
        var userIndexes = userEntity!.GetIndexes().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(userIndexes.Any(i => i.Properties.Any(p => p.Name == "Username") && i.IsUnique), Is.True,
                "Unique index on Username must exist.");
            Assert.That(userIndexes.Any(i => i.Properties.Any(p => p.Name == "Email") && i.IsUnique), Is.True,
                "Unique index on Email must exist.");
        });

        // 2. Verify RefreshTokens entity metadata structure & FK
        var tokenEntity = db.Model.FindEntityType(typeof(RefreshToken));
        Assert.That(tokenEntity, Is.Not.Null, "RefreshTokens entity must exist in model metadata.");
        var tokenFks = tokenEntity!.GetForeignKeys().ToList();
        Assert.That(tokenFks.Any(fk => fk.PrincipalEntityType.ClrType == typeof(User) && fk.DeleteBehavior == DeleteBehavior.Cascade), Is.True,
            "Cascade foreign key from RefreshToken to User must be intact.");

        // 3. Verify user and session data continuity under migrated schema
        var userId = Guid.NewGuid();
        var username = $"usr_{Guid.NewGuid():N}"[..12];
        var email = $"auth_grp6_{Guid.NewGuid():N}@test.com";
        var tokenHash = $"hash_{Guid.NewGuid():N}";
        var sessionId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync(
            @"INSERT INTO Users (Id, Username, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt)
              VALUES (@p0, @p1, @p2, 'pwd_hash', 'Group6 User', 'OrchardOwner', 1, 0, @p3);
              INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, SessionId)
              VALUES (NEWID(), @p0, @p4, @p5, @p3, @p6);",
            userId, username, email, _now, tokenHash, _now.AddDays(7), sessionId);

        var loadedUser = await db.Users.Include(u => u.RefreshTokens).FirstOrDefaultAsync(u => u.Id == userId);
        Assert.That(loadedUser, Is.Not.Null, "User must be retrievable.");
        Assert.Multiple(() =>
        {
            Assert.That(loadedUser!.Username, Is.EqualTo(username));
            Assert.That(loadedUser.Email, Is.EqualTo(email));
            Assert.That(loadedUser.Role, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(loadedUser.IsActive, Is.True);
            Assert.That(loadedUser.RefreshTokens, Has.Count.EqualTo(1));
            Assert.That(loadedUser.RefreshTokens.First().SessionId, Is.EqualTo(sessionId));
            Assert.That(loadedUser.RefreshTokens.First().IsRevoked, Is.False);
            Assert.That(loadedUser.RefreshTokens.First().ExpiresAt, Is.GreaterThan(_now));
        });
    }
}
