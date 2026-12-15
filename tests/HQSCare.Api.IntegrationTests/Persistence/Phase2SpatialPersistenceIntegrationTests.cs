using System.Globalization;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class Phase2SpatialPersistenceIntegrationTests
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
    private static readonly DateOnly _today = new(2026, 10, 22);

    [SetUp]
    public void SetUp()
    {
        _factory = new MigrationTestWebApplicationFactory();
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
    public async Task RoundTrip_SpatialHierarchyAndPlant_ShouldPersistAndReloadCorrectly()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create(
            "Vườn Cam Test",
            "Bắc Ninh",
            1000m);
        orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 106.5, 10.5));
        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO-{Guid.NewGuid():N}"[..10]);
#endif

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
#endif

        var variety = Variety.Create(fruitType.Id, "Cam Sành");
        await db.Varieties.AddAsync(variety);
#if !NAME_KEY_DROP
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

        var zone = Zone.Create(orchard.Id, "Khu Vực 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateLineString(106.12, 10.12, 106.28, 10.28));
        await db.AddRangeAsync(zone, row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-01";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-01";
#endif

        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        await db.PlantPositions.AddAsync(position);

        var plant = Plant.Create(position.Id, variety.Id, _today.AddDays(-10), _today, "Cay test").Value;
        await db.Plants.AddAsync(plant);

        await db.SaveChangesAsync();

        // Reload
        var loadedZone = await db.Zones.AsNoTracking().Where(z => z.Id == zone.Id)
            .Select(z => new
            {
#if NAME_KEY_DROP
                NameKey = EF.Property<byte[]>(z, "NormalizedNameKey"),
#else
                ZoneCode = EF.Property<string>(z, "ZoneCode"),
#endif
                z.ZonePolygon
            }).FirstOrDefaultAsync();
        var loadedRow = await db.PlantingRows.AsNoTracking().Where(r => r.Id == row.Id)
            .Select(r => new
            {
#if NAME_KEY_DROP
                NameKey = EF.Property<byte[]>(r, "NormalizedNameKey"),
#else
                RowCode = EF.Property<string>(r, "RowCode"),
#endif
                r.RowLineGeometry
            }).FirstOrDefaultAsync();
        var loadedPosition = await db.PlantPositions.AsNoTracking().FirstOrDefaultAsync(p => p.Id == position.Id);
        var loadedPlant = await db.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == plant.Id);

        Assert.Multiple(() =>
        {
            Assert.That(loadedZone, Is.Not.Null);
            Assert.That(loadedRow, Is.Not.Null);
#if NAME_KEY_DROP
            Assert.That(loadedZone!.NameKey, Is.EqualTo(NormalizedNameKey.Encode("Khu Vực 1")));
            Assert.That(loadedRow!.NameKey, Is.EqualTo(NormalizedNameKey.Encode("Hàng 1")));
#else
            Assert.That(loadedZone!.ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(loadedRow!.RowCode, Is.EqualTo("ROW-01"));
#endif
            Assert.That(loadedZone.ZonePolygon.SRID, Is.EqualTo(4326));
            Assert.That(loadedRow.RowLineGeometry.SRID, Is.EqualTo(4326));

            Assert.That(loadedPosition, Is.Not.Null);
            Assert.That(loadedPosition!.PositionCode, Is.EqualTo(1));
            Assert.That(loadedPosition.Coordinates.SRID, Is.EqualTo(4326));

            Assert.That(loadedPlant, Is.Not.Null);
            Assert.That(loadedPlant!.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(loadedPlant.PlantingDate, Is.EqualTo(_today.AddDays(-10)));
        });
    }

    [Test]
    public async Task FilteredUniqueIndex_UQ_Plants_ActivePlant_Per_Position_ShouldAllowMultipleTerminalPlants_AndRejectSecondActivePlant()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create("Vườn Test", "Địa chỉ");
        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO-{Guid.NewGuid():N}"[..10]);
#endif

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
#endif

        var variety = Variety.Create(fruitType.Id, "Bưởi Da Xanh");
        await db.Varieties.AddAsync(variety);
#if !NAME_KEY_DROP
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

        var zone = Zone.Create(orchard.Id, "Khu Vực 2", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "Hàng 2", CreateLineString(106.12, 10.12, 106.28, 10.28));
        await db.AddRangeAsync(zone, row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-02";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-02";
#endif

        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        await db.PlantPositions.AddAsync(position);

        // 1. Multiple terminal plants at same position are permitted per TC-10
        var historicalEndedPlant = Plant.CreateHistorical(position.Id, variety.Id, _today.AddDays(-60), PlantLifecycleStatus.Ended, _today.AddDays(-40), _today, "Cây hết chu kỳ").Value;
        var historicalDeadPlant = Plant.CreateHistorical(position.Id, variety.Id, _today.AddDays(-39), PlantLifecycleStatus.Dead, _today.AddDays(-30), _today, "Cây chết bệnh").Value;
        var historicalRemovedPlant = Plant.CreateHistorical(position.Id, variety.Id, _today.AddDays(-29), PlantLifecycleStatus.Removed, _today.AddDays(-20), _today, "Cây chặt bỏ").Value;

        await db.Plants.AddRangeAsync(historicalEndedPlant, historicalDeadPlant, historicalRemovedPlant);
        await db.SaveChangesAsync();

        // 2. Exactly one Active plant at this position succeeds
        var activePlant1 = Plant.Create(position.Id, variety.Id, _today.AddDays(-19), _today).Value;
        await db.Plants.AddAsync(activePlant1);
        await db.SaveChangesAsync();

        // 3. Attempting to insert a second active plant at same position must violate unique index
        var activePlant2 = Plant.Create(position.Id, variety.Id, _today.AddDays(-5), _today).Value;
        await db.Plants.AddAsync(activePlant2);

        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(ex, Is.Not.Null);

        var sqlEx = ex!.InnerException as SqlException;
        Assert.That(sqlEx, Is.Not.Null, "InnerException must be a SqlException.");
        Assert.That(sqlEx!.Number, Is.EqualTo(2601).Or.EqualTo(2627),
            "Violation must be unique index duplicate key error (SQL 2601 or 2627).");
        Assert.That(sqlEx.Message, Does.Contain("UQ_Plants_ActivePlant_Per_Position"),
            "Error message must specify index UQ_Plants_ActivePlant_Per_Position.");
    }

    [Test]
    public async Task CompositeUniqueIndexes_ShouldEnforceUniquenessAcrossHierarchy()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create("Vườn Composite", "Địa chỉ");
        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO-{Guid.NewGuid():N}"[..10]);
#endif

        var zone = Zone.Create(orchard.Id, "Zone Comp", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "Row Comp", CreateLineString(106.12, 10.12, 106.28, 10.28));
        await db.AddRangeAsync(zone, row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-COMP";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-COMP";
#endif

        var position = PlantPosition.Create(row.Id, 10, CreatePoint(106.15, 10.15));
        await db.PlantPositions.AddAsync(position);
        await db.SaveChangesAsync();

#if NAME_KEY_DROP
        const string zoneConflictIndex = "UX_Zones_MemberOrchardId_NormalizedNameKey";
        var dupZone = Zone.Create(orchard.Id, "ZONE  COMP", CreatePolygon(106.4, 10.4, 106.6, 10.6));
        await db.Zones.AddAsync(dupZone);
#else
        const string zoneConflictIndex = "IX_Zones_MemberOrchardId_ZoneCode";
        var dupZone = Zone.Create(orchard.Id, "Zone Comp Duplicate", CreatePolygon(106.4, 10.4, 106.6, 10.6));
        await db.Zones.AddAsync(dupZone);
        db.Entry(dupZone).Property<string>("ZoneCode").CurrentValue = "ZN-COMP";
#endif
        var exZone = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        var sqlExZone = exZone?.InnerException as SqlException;
        Assert.That(sqlExZone?.Number, Is.EqualTo(2601).Or.EqualTo(2627));
        Assert.That(sqlExZone?.Message, Does.Contain(zoneConflictIndex));
        db.Entry(dupZone).State = EntityState.Detached;

#if NAME_KEY_DROP
        const string rowConflictIndex = "UX_PlantingRows_ZoneId_NormalizedNameKey";
        var dupRow = PlantingRow.Create(zone.Id, "ROW  COMP", CreateLineString(106.15, 10.15, 106.25, 10.25));
        await db.PlantingRows.AddAsync(dupRow);
#else
        const string rowConflictIndex = "IX_PlantingRows_ZoneId_RowCode";
        var dupRow = PlantingRow.Create(zone.Id, "Row Comp Duplicate", CreateLineString(106.15, 10.15, 106.25, 10.25));
        await db.PlantingRows.AddAsync(dupRow);
        db.Entry(dupRow).Property<string>("RowCode").CurrentValue = "ROW-COMP";
#endif
        var exRow = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        var sqlExRow = exRow?.InnerException as SqlException;
        Assert.That(sqlExRow?.Number, Is.EqualTo(2601).Or.EqualTo(2627));
        Assert.That(sqlExRow?.Message, Does.Contain(rowConflictIndex));
        db.Entry(dupRow).State = EntityState.Detached;

        // 3. Duplicate PositionCode in same Row -> IX_PlantPositions_PlantingRowId_PositionCode
        var dupPosition = PlantPosition.Create(row.Id, 10, CreatePoint(106.20, 10.20));
        await db.PlantPositions.AddAsync(dupPosition);
        var exPos = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        var sqlExPos = exPos?.InnerException as SqlException;
        Assert.That(sqlExPos?.Number, Is.EqualTo(2601).Or.EqualTo(2627));
        Assert.That(sqlExPos?.Message, Does.Contain("IX_PlantPositions_PlantingRowId_PositionCode"));
        db.Entry(dupPosition).State = EntityState.Detached;
    }

    [Test]
    public async Task ZoneCode_WhenSharedAcrossOrchards_PersistsBothZonesWithTheirOwnScope()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var firstOrchard = MemberOrchard.Create("First zone code scope orchard", "Test address");
        var secondOrchard = MemberOrchard.Create("Second zone code scope orchard", "Test address");
        await db.MemberOrchards.AddRangeAsync([firstOrchard, secondOrchard], ct);
#if NAME_KEY_DROP
        const string secondZoneName = "FIRST  ZONE";
#else
        const string secondZoneName = "Second zone";
        db.Entry(firstOrchard).Property<string>("OrchardCode").CurrentValue = $"VO-{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        db.Entry(secondOrchard).Property<string>("OrchardCode").CurrentValue = $"VO-{Guid.NewGuid():N}"[..10].ToUpperInvariant();
#endif
        var firstZone = Zone.Create(firstOrchard.Id, "First zone", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var secondZone = Zone.Create(secondOrchard.Id, secondZoneName, CreatePolygon(106.4, 10.4, 106.6, 10.6));
        await db.Zones.AddRangeAsync([firstZone, secondZone], ct);
#if !NAME_KEY_DROP
        const string sharedZoneCode = "ZN-SCOPE-SHARED";
        db.Entry(firstZone).Property<string>("ZoneCode").CurrentValue = sharedZoneCode;
        db.Entry(secondZone).Property<string>("ZoneCode").CurrentValue = sharedZoneCode;
#endif
        await db.SaveChangesAsync(ct);

        var persisted = await db.Zones.AsNoTracking()
            .Where(zone => zone.Id == firstZone.Id || zone.Id == secondZone.Id)
            .Select(zone => new
            {
                zone.Id,
                zone.MemberOrchardId,
#if NAME_KEY_DROP
                Key = EF.Property<byte[]>(zone, "NormalizedNameKey")
#else
                Code = EF.Property<string>(zone, "ZoneCode")
#endif
            })
            .ToListAsync(ct);
        (Guid, Guid)[] expectedParents = [(firstZone.Id, firstOrchard.Id), (secondZone.Id, secondOrchard.Id)];
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Select(zone => (zone.Id, zone.MemberOrchardId)), Is.EquivalentTo(expectedParents));
#if NAME_KEY_DROP
            Assert.That(persisted.Select(zone => zone.Key), Is.All.EqualTo(NormalizedNameKey.Encode("First zone")));
#else
            Assert.That(persisted.Select(zone => zone.Code), Is.All.EqualTo(sharedZoneCode));
#endif
        });
    }

    [Test]
    public async Task RowCode_WhenSharedAcrossZones_PersistsBothRowsWithTheirOwnScope()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchard = MemberOrchard.Create("Row code scope orchard", "Test address");
        await db.MemberOrchards.AddAsync(orchard, ct);
        var firstZone = Zone.Create(orchard.Id, "First zone", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var secondZone = Zone.Create(orchard.Id, "Second zone", CreatePolygon(106.4, 10.4, 106.6, 10.6));
        await db.Zones.AddRangeAsync([firstZone, secondZone], ct);
#if NAME_KEY_DROP
        const string secondRowName = "FIRST  ROW";
#else
        const string secondRowName = "Second row";
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"VO-{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        db.Entry(firstZone).Property<string>("ZoneCode").CurrentValue = "ZN-SCOPE-01";
        db.Entry(secondZone).Property<string>("ZoneCode").CurrentValue = "ZN-SCOPE-02";
#endif
        var firstRow = PlantingRow.Create(firstZone.Id, "First row", CreateLineString(106.12, 10.12, 106.28, 10.28));
        var secondRow = PlantingRow.Create(secondZone.Id, secondRowName, CreateLineString(106.42, 10.42, 106.58, 10.58));
        await db.PlantingRows.AddRangeAsync([firstRow, secondRow], ct);
#if !NAME_KEY_DROP
        const string sharedRowCode = "ROW-SCOPE-SHARED";
        db.Entry(firstRow).Property<string>("RowCode").CurrentValue = sharedRowCode;
        db.Entry(secondRow).Property<string>("RowCode").CurrentValue = sharedRowCode;
#endif
        await db.SaveChangesAsync(ct);

        var persisted = await db.PlantingRows.AsNoTracking()
            .Where(row => row.Id == firstRow.Id || row.Id == secondRow.Id)
            .Select(row => new
            {
                row.Id,
                row.ZoneId,
#if NAME_KEY_DROP
                Key = EF.Property<byte[]>(row, "NormalizedNameKey")
#else
                Code = EF.Property<string>(row, "RowCode")
#endif
            })
            .ToListAsync(ct);
        (Guid, Guid)[] expectedParents = [(firstRow.Id, firstZone.Id), (secondRow.Id, secondZone.Id)];
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Select(row => (row.Id, row.ZoneId)), Is.EquivalentTo(expectedParents));
#if NAME_KEY_DROP
            Assert.That(persisted.Select(row => row.Key), Is.All.EqualTo(NormalizedNameKey.Encode("First row")));
#else
            Assert.That(persisted.Select(row => row.Code), Is.All.EqualTo(sharedRowCode));
#endif
        });
    }

    [Test]
    public async Task CascadeDelete_Zone_ShouldCascadeToPlantingRowsAndPositions()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create("Vườn Test Cascade", "Địa chỉ");
        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO-{Guid.NewGuid():N}"[..10]);
#endif

        var zone = Zone.Create(orchard.Id, "Khu Vực 3", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "Hàng 3", CreateLineString(106.12, 10.12, 106.28, 10.28));
        await db.AddRangeAsync(zone, row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-03";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-03";
#endif

        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        await db.PlantPositions.AddAsync(position);

        await db.SaveChangesAsync();

        // T3: Detach entities from tracker so EF Core client fixup does not simulate cascade delete in-memory
        db.ChangeTracker.Clear();

        // Delete Zone physically via parameterized SQL execution on database engine
        var rowsAffected = await db.Database.ExecuteSqlRawAsync("DELETE FROM [Zones] WHERE [Id] = {0}", zone.Id);
        Assert.That(rowsAffected, Is.GreaterThanOrEqualTo(1));

        // Verify physical cascade deletion by querying SQL Server with AsNoTracking
        var remainingRow = await db.PlantingRows.AsNoTracking().FirstOrDefaultAsync(r => r.Id == row.Id);
        var remainingPosition = await db.PlantPositions.AsNoTracking().FirstOrDefaultAsync(p => p.Id == position.Id);

        Assert.Multiple(() =>
        {
            Assert.That(remainingRow, Is.Null, "PlantingRow must be deleted by physical database cascade delete.");
            Assert.That(remainingPosition, Is.Null, "PlantPosition must be deleted by physical database cascade delete.");
        });
    }

    [Test]
    public async Task RestrictDelete_PlantPosition_And_Variety_And_MemberOrchard_WithChildren_ShouldFail()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create("Vườn Test Restrict", "Địa chỉ");
        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO-{Guid.NewGuid():N}"[..10]);
#endif

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
#endif

        var variety = Variety.Create(fruitType.Id, "Cam Xã Đoài");
        await db.Varieties.AddAsync(variety);
#if !NAME_KEY_DROP
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

        var zone = Zone.Create(orchard.Id, "Khu Vực 4", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "Hàng 4", CreateLineString(106.12, 10.12, 106.28, 10.28));
        await db.AddRangeAsync(zone, row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-04";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-04";
#endif

        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        await db.PlantPositions.AddAsync(position);

        var plant = Plant.Create(position.Id, variety.Id, _today.AddDays(-10), _today).Value;
        await db.Plants.AddAsync(plant);

        await db.SaveChangesAsync();

        // T3: Detach entities from tracker so EF Core does not throw InvalidOperationException
        // due to in-memory required relationships when executing physical deletes.
        db.ChangeTracker.Clear();

        // 1. Delete PlantPosition when Plant exists must fail with SqlException error 547
        var exPos = Assert.ThrowsAsync<SqlException>(async () =>
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [PlantPositions] WHERE [Id] = {0}", position.Id));
        Assert.That(exPos, Is.Not.Null);
        Assert.That(exPos!.Number, Is.EqualTo(547), "SQL Server error 547 must be raised for foreign key constraint violation.");
        Assert.That(exPos.Message, Does.Contain("FK_Plants_PlantPositions_PlantPositionId"),
            "Error message must specify FK_Plants_PlantPositions_PlantPositionId.");

        // 2. Delete Variety when Plant exists must fail with SqlException error 547
        var exVar = Assert.ThrowsAsync<SqlException>(async () =>
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [Varieties] WHERE [Id] = {0}", variety.Id));
        Assert.That(exVar, Is.Not.Null);
        Assert.That(exVar!.Number, Is.EqualTo(547), "SQL Server error 547 must be raised for foreign key constraint violation.");
        Assert.That(exVar.Message, Does.Contain("FK_Plants_Varieties_VarietyId"),
            "Error message must specify FK_Plants_Varieties_VarietyId.");

        // 3. Delete MemberOrchard when Zone exists must fail with SqlException error 547
        var exOrchard = Assert.ThrowsAsync<SqlException>(async () =>
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [MemberOrchards] WHERE [Id] = {0}", orchard.Id));
        Assert.That(exOrchard, Is.Not.Null);
        Assert.That(exOrchard!.Number, Is.EqualTo(547), "SQL Server error 547 must be raised for foreign key constraint violation.");
        Assert.That(exOrchard.Message, Does.Contain("FK_Zones_MemberOrchards_MemberOrchardId"),
            "Error message must specify FK_Zones_MemberOrchards_MemberOrchardId.");

        // Verify child records remain intact
        var survivingPlant = await db.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == plant.Id);
        var survivingZone = await db.Zones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == zone.Id);
        Assert.That(survivingPlant, Is.Not.Null);
        Assert.That(survivingZone, Is.Not.Null);
    }

    [Test]
    public async Task SelfReferencingForeignKey_ReplacesPlantId_OnDeleteNoAction_RawDeleteShouldThrowSqlException547AndPreserveRecords()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create("Vườn NoAction", "Địa chỉ");
        await db.MemberOrchards.AddAsync(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO-{Guid.NewGuid():N}"[..10]);
#endif

        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(fruitType);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}"[..10]);
#endif

        var variety = Variety.Create(fruitType.Id, "Bưởi Phúc Trạch");
        await db.Varieties.AddAsync(variety);
#if !NAME_KEY_DROP
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR-{Guid.NewGuid():N}"[..10]);
#endif

        var zone = Zone.Create(orchard.Id, "Khu NoAction", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "Hàng NoAction", CreateLineString(106.12, 10.12, 106.28, 10.28));
        await db.AddRangeAsync(zone, row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-NOACT";
        db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-NOACT";
#endif

        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        await db.PlantPositions.AddAsync(position);

        var oldPlant = Plant.CreateHistorical(position.Id, variety.Id, _today.AddDays(-50), PlantLifecycleStatus.Ended, _today.AddDays(-20), _today, "Hết chu kỳ").Value;
        await db.Plants.AddAsync(oldPlant);
        await db.SaveChangesAsync();

        var replacementResult = Plant.ReplacePlant(oldPlant, variety.Id, _today.AddDays(-19), _today);
        Assert.That(replacementResult.IsSuccess, Is.True);
        var newPlant = replacementResult.Value.newPlant;
        await db.Plants.AddAsync(newPlant);
        await db.SaveChangesAsync();

        Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(oldPlant.Id));

        // T3: Detach entities from tracker so EF Core client fixup does not intercept before delete.
        db.ChangeTracker.Clear();

        // Attempt to delete referenced old plant physically via raw parameterized SQL; database engine must enforce ON DELETE NO ACTION
        var ex = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [Plants] WHERE [Id] = {0}", oldPlant.Id);
        });

        Assert.That(ex!.Number, Is.EqualTo(547), "Engine must reject deletion of referenced plant with foreign key violation (Error 547).");
        Assert.That(ex.Message, Does.Contain("FK_Plants_Plants_ReplacesPlantId"), "SqlException must identify the exact foreign key constraint.");

        // Reload both old plant and new plant from database without tracking to verify both records and relationship link are preserved intact
        var reloadedOldPlant = await db.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == oldPlant.Id);
        var reloadedNewPlant = await db.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == newPlant.Id);

        Assert.That(reloadedOldPlant, Is.Not.Null, "Old plant must be preserved intact.");
        Assert.That(reloadedNewPlant, Is.Not.Null, "New plant must be preserved intact.");
        Assert.That(reloadedNewPlant!.ReplacesPlantId, Is.EqualTo(oldPlant.Id), "ReplacesPlantId link must remain pointing to old plant.");
    }

    [Test]
    public async Task SpatialIndexes_Metadata_ShouldHaveExactConfigurationAndBoundingBox()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT
                si.name AS IndexName,
                t.name AS TableName,
                c.name AS ColumnName,
                si.tessellation_scheme AS TessellationScheme,
                sit.bounding_box_xmin AS XMin,
                sit.bounding_box_ymin AS YMin,
                sit.bounding_box_xmax AS XMax,
                sit.bounding_box_ymax AS YMax,
                sit.level_1_grid AS Level1,
                sit.level_2_grid AS Level2,
                sit.level_3_grid AS Level3,
                sit.level_4_grid AS Level4,
                sit.level_1_grid_desc AS Level1Desc,
                sit.level_2_grid_desc AS Level2Desc,
                sit.level_3_grid_desc AS Level3Desc,
                sit.level_4_grid_desc AS Level4Desc,
                sit.cells_per_object AS CellsPerObject
            FROM sys.spatial_indexes si
            JOIN sys.tables t ON si.object_id = t.object_id
            JOIN sys.index_columns ic ON si.object_id = ic.object_id AND si.index_id = ic.index_id
            JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
            JOIN sys.spatial_index_tessellations sit ON si.object_id = sit.object_id AND si.index_id = sit.index_id
            WHERE si.name IN ('SI_Zones_ZonePolygon', 'SI_MemberOrchards_Boundary')";

        var spatialIndexes = new Dictionary<string, (string TableName, string ColumnName, string Scheme, double XMin, double YMin, double XMax, double YMax, short L1, short L2, short L3, short L4, string L1Desc, string L2Desc, string L3Desc, string L4Desc, int Cells)>();

        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                var indexName = reader.GetString(0);
                spatialIndexes[indexName] = (
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    Convert.ToDouble(reader.GetValue(4), CultureInfo.InvariantCulture),
                    Convert.ToDouble(reader.GetValue(5), CultureInfo.InvariantCulture),
                    Convert.ToDouble(reader.GetValue(6), CultureInfo.InvariantCulture),
                    Convert.ToDouble(reader.GetValue(7), CultureInfo.InvariantCulture),
                    Convert.ToInt16(reader.GetValue(8), CultureInfo.InvariantCulture),
                    Convert.ToInt16(reader.GetValue(9), CultureInfo.InvariantCulture),
                    Convert.ToInt16(reader.GetValue(10), CultureInfo.InvariantCulture),
                    Convert.ToInt16(reader.GetValue(11), CultureInfo.InvariantCulture),
                    reader.GetString(12),
                    reader.GetString(13),
                    reader.GetString(14),
                    reader.GetString(15),
                    Convert.ToInt32(reader.GetValue(16), CultureInfo.InvariantCulture)
                );
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(spatialIndexes, Does.ContainKey("SI_Zones_ZonePolygon"), "SI_Zones_ZonePolygon must exist.");
            var zoneIdx = spatialIndexes["SI_Zones_ZonePolygon"];
            Assert.That(zoneIdx.TableName, Is.EqualTo("Zones"));
            Assert.That(zoneIdx.ColumnName, Is.EqualTo("ZonePolygon"));
            Assert.That(zoneIdx.Scheme, Is.EqualTo("GEOMETRY_GRID"));
            Assert.That(zoneIdx.XMin, Is.EqualTo(102.0));
            Assert.That(zoneIdx.YMin, Is.EqualTo(8.0));
            Assert.That(zoneIdx.XMax, Is.EqualTo(110.0));
            Assert.That(zoneIdx.YMax, Is.EqualTo(24.0));
            Assert.That(zoneIdx.L1, Is.EqualTo(64), "Grid level 1 must be MEDIUM (64 in catalog).");
            Assert.That(zoneIdx.L2, Is.EqualTo(64), "Grid level 2 must be MEDIUM (64 in catalog).");
            Assert.That(zoneIdx.L3, Is.EqualTo(64), "Grid level 3 must be MEDIUM (64 in catalog).");
            Assert.That(zoneIdx.L4, Is.EqualTo(64), "Grid level 4 must be MEDIUM (64 in catalog).");
            Assert.That(zoneIdx.L1Desc, Is.EqualTo("MEDIUM"));
            Assert.That(zoneIdx.L2Desc, Is.EqualTo("MEDIUM"));
            Assert.That(zoneIdx.L3Desc, Is.EqualTo("MEDIUM"));
            Assert.That(zoneIdx.L4Desc, Is.EqualTo("MEDIUM"));
            Assert.That(zoneIdx.Cells, Is.EqualTo(16));

            Assert.That(spatialIndexes, Does.ContainKey("SI_MemberOrchards_Boundary"), "SI_MemberOrchards_Boundary must exist.");
            var orchardIdx = spatialIndexes["SI_MemberOrchards_Boundary"];
            Assert.That(orchardIdx.TableName, Is.EqualTo("MemberOrchards"));
            Assert.That(orchardIdx.ColumnName, Is.EqualTo("Boundary"));
            Assert.That(orchardIdx.Scheme, Is.EqualTo("GEOMETRY_GRID"));
            Assert.That(orchardIdx.XMin, Is.EqualTo(102.0));
            Assert.That(orchardIdx.YMin, Is.EqualTo(8.0));
            Assert.That(orchardIdx.XMax, Is.EqualTo(110.0));
            Assert.That(orchardIdx.YMax, Is.EqualTo(24.0));
            Assert.That(orchardIdx.L1, Is.EqualTo(64), "Grid level 1 must be MEDIUM (64 in catalog).");
            Assert.That(orchardIdx.L2, Is.EqualTo(64), "Grid level 2 must be MEDIUM (64 in catalog).");
            Assert.That(orchardIdx.L3, Is.EqualTo(64), "Grid level 3 must be MEDIUM (64 in catalog).");
            Assert.That(orchardIdx.L4, Is.EqualTo(64), "Grid level 4 must be MEDIUM (64 in catalog).");
            Assert.That(orchardIdx.L1Desc, Is.EqualTo("MEDIUM"));
            Assert.That(orchardIdx.L2Desc, Is.EqualTo("MEDIUM"));
            Assert.That(orchardIdx.L3Desc, Is.EqualTo("MEDIUM"));
            Assert.That(orchardIdx.L4Desc, Is.EqualTo("MEDIUM"));
            Assert.That(orchardIdx.Cells, Is.EqualTo(16));
        });
    }

    [Test]
    public async Task ForeignKeys_ShouldAllHavePhysicalIndexes()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT
                t.name AS TableName,
                c.name AS ColumnName,
                fk.name AS ForeignKeyName
            FROM sys.foreign_keys fk
            JOIN sys.tables t ON fk.parent_object_id = t.object_id
            JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
            JOIN sys.columns c ON fkc.parent_object_id = c.object_id AND fkc.parent_column_id = c.column_id
            WHERE t.name IN ('Zones', 'PlantingRows', 'PlantPositions', 'Plants')";

        var fks = new List<(string TableName, string ColumnName, string FkName)>();
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                fks.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }
        }

        Assert.That(fks, Has.Count.EqualTo(6), "Batch 2 must have exactly 6 foreign keys.");

        // Verify each FK column is the leading column of at least one physical index
        foreach (var (tableName, columnName, fkName) in fks)
        {
            await using var idxCmd = connection.CreateCommand();
            idxCmd.CommandText = @"
                SELECT COUNT(1)
                FROM sys.indexes i
                JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
                JOIN sys.tables t ON i.object_id = t.object_id
                WHERE t.name = @tableName AND c.name = @columnName AND ic.key_ordinal = 1";

            idxCmd.Parameters.Add(new SqlParameter("@tableName", tableName));
            idxCmd.Parameters.Add(new SqlParameter("@columnName", columnName));

            var count = Convert.ToInt32(await idxCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.That(count, Is.GreaterThanOrEqualTo(1),
                $"Foreign key {fkName} on {tableName}.{columnName} must have a corresponding physical index with the column as leading key.");
        }
    }

    [Test]
    public async Task ModelMetadata_NoPendingMigrations_And_NoModelChanges()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var pendingMigrations = await db.Database.GetPendingMigrationsAsync();
        Assert.That(pendingMigrations, Is.Empty, "Database should have no pending migrations.");

        await using var expand = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        var hasModelChanges = expand.Database.HasPendingModelChanges();
        Assert.That(hasModelChanges, Is.False, "Current model must match snapshot with no pending changes.");
    }

    [Test]
    public async Task MigrationUpgrade_FromAuthEvolutionBaseline_ShouldPreserveDataAndApplyBatch2()
    {
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];

        await using var context = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        var ct = TestContext.CurrentContext.CancellationToken;

        var baselineUserId = Guid.NewGuid();
        var baselineEmail = $"baseline_{uniqueSuffix}@hqscare.com";
        var baselineUsername = $"user_{uniqueSuffix}";
        var baselineTokenId = Guid.NewGuid();
        var baselineTokenHash = $"token_hash_{uniqueSuffix}";
        var fruitTypeId = Guid.NewGuid();
        var fruitTypeCode = $"FT_{uniqueSuffix}";
        var varietyId = Guid.NewGuid();
        var varietyCode = $"VR_{uniqueSuffix}";
        var orchardId = Guid.NewGuid();
        var orchardCode = $"ORC_{uniqueSuffix}";

        Zone? zone = null;
        PlantingRow? row = null;
        PlantPosition? position = null;
        Plant? plant = null;

        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(context, "20261021150000_Phase1B_Auth_Evolution_Username_And_Roles");
        try
        {
            // 2. Seed baseline data in exact Phase 1B schema (Users with Username & Role, RefreshTokens, FruitTypes, Varieties, MemberOrchards)
            await context.Database.ExecuteSqlRawAsync(
                @"INSERT INTO Users (Id, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt, RowVersion, Username)
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, DEFAULT, {8})",
                baselineUserId, baselineEmail, "BaselinePass123!", "Baseline Orchard Owner", Roles.OrchardOwner, 1, 0, DateTimeOffset.UtcNow, baselineUsername);

            await context.Database.ExecuteSqlRawAsync(
                @"INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, SessionId)
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5})",
                baselineTokenId, baselineUserId, baselineTokenHash, DateTimeOffset.UtcNow.AddDays(7), DateTimeOffset.UtcNow, Guid.NewGuid());

            await context.Database.ExecuteSqlRawAsync(
                @"INSERT INTO FruitTypes (Id, Code, Name, Description, Status, RowVersion)
                  VALUES ({0}, {1}, {2}, {3}, {4}, DEFAULT)",
                fruitTypeId, fruitTypeCode, "Bưởi Da Xanh", "Mô tả bưởi da xanh", "Active");

            await context.Database.ExecuteSqlRawAsync(
                @"INSERT INTO Varieties (Id, FruitTypeId, Code, Name, Description, Status, RowVersion)
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5}, DEFAULT)",
                varietyId, fruitTypeId, varietyCode, "Bưởi Năm Roi", "Giống bưởi năm roi", "Active");

            await context.Database.ExecuteSqlRawAsync(
                @"INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, ApproximateArea, OwnerId, Status, RowVersion)
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, DEFAULT)",
                orchardId, orchardCode, "Vườn Test Baseline", "123 Đường Tỉnh 884, Châu Thành, Bến Tre", 5000.0000m, baselineUserId, "Active");

            // 3. Upgrade to latest migration (Batch 2 AddSpatialHierarchyAndPlants)
            await lease.VerifyAsync(ct);
            await context.Database.MigrateAsync(ct);
            await lease.VerifyAsync(ct);

            // 4. Verify baseline data preserved intact via untracked queries
            context.ChangeTracker.Clear();
            var reloadedUser = await context.Users.AsNoTracking().Include(u => u.RefreshTokens).FirstOrDefaultAsync(u => u.Id == baselineUserId);
            var reloadedToken = await context.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Id == baselineTokenId);
            var reloadedFruitType = await context.FruitTypes.AsNoTracking().Where(ft => ft.Id == fruitTypeId)
                .Select(ft => new { ft.Name, Code = EF.Property<string>(ft, "Code") }).FirstOrDefaultAsync();
            var reloadedVariety = await context.Varieties.AsNoTracking().Where(v => v.Id == varietyId)
                .Select(v => new { v.FruitTypeId, v.Name, Code = EF.Property<string>(v, "Code") }).FirstOrDefaultAsync();
            var reloadedOrchard = await context.MemberOrchards.AsNoTracking().Where(o => o.Id == orchardId)
                .Select(o => new { OrchardCode = EF.Property<string>(o, "OrchardCode"), o.OwnerId, o.Address, o.ApproximateArea })
                .FirstOrDefaultAsync();

            Assert.Multiple(() =>
            {
                Assert.That(reloadedUser, Is.Not.Null, "Baseline user must still exist after upgrade.");
                Assert.That(reloadedUser!.Username, Is.EqualTo(baselineUsername));
                Assert.That(reloadedUser.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(reloadedUser.Email, Is.EqualTo(baselineEmail));
                Assert.That(reloadedUser.RefreshTokens, Has.Count.EqualTo(1));

                Assert.That(reloadedToken, Is.Not.Null, "Refresh token must still exist after upgrade.");
                Assert.That(reloadedToken!.TokenHash, Is.EqualTo(baselineTokenHash));
                Assert.That(reloadedToken.UserId, Is.EqualTo(baselineUserId));

                Assert.That(reloadedFruitType, Is.Not.Null, "FruitType must still exist after upgrade.");
                Assert.That(reloadedFruitType!.Code, Is.EqualTo(fruitTypeCode));
                Assert.That(reloadedFruitType.Name, Is.EqualTo("Bưởi Da Xanh"));

                Assert.That(reloadedVariety, Is.Not.Null, "Variety must still exist after upgrade.");
                Assert.That(reloadedVariety!.Code, Is.EqualTo(varietyCode));
                Assert.That(reloadedVariety.FruitTypeId, Is.EqualTo(fruitTypeId));
                Assert.That(reloadedVariety.Name, Is.EqualTo("Bưởi Năm Roi"));

                Assert.That(reloadedOrchard, Is.Not.Null, "Member orchard must still exist after upgrade.");
                Assert.That(reloadedOrchard!.OrchardCode, Is.EqualTo(orchardCode));
                Assert.That(reloadedOrchard.OwnerId, Is.EqualTo(baselineUserId));
                Assert.That(reloadedOrchard.Address, Is.EqualTo("123 Đường Tỉnh 884, Châu Thành, Bến Tre"));
                Assert.That(reloadedOrchard.ApproximateArea, Is.EqualTo(5000.0000m));
            });

            // 5. Verify Batch 2 new tables function correctly after migration upgrade
            var zoneLegacyCode = "ZN-UPG";
            zone = Zone.Create(orchardId, "Zone Upgrade", CreatePolygon(106.1, 10.1, 106.3, 10.3));
            await context.Zones.AddAsync(zone);
            context.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
            var rowLegacyCode = "ROW-UPG";
            row = PlantingRow.Create(zone.Id, "Row Upgrade", CreateLineString(106.12, 10.12, 106.28, 10.28));
            await context.PlantingRows.AddAsync(row);
            context.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
            position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
            await context.PlantPositions.AddAsync(position);
            plant = Plant.Create(position.Id, varietyId, _today.AddDays(-10), _today).Value;
            await context.Plants.AddAsync(plant);
            await context.SaveChangesAsync();

            context.ChangeTracker.Clear();
            var loadedPlant = await context.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == plant.Id);
            Assert.That(loadedPlant, Is.Not.Null, "Batch 2 plants table must function correctly after upgrade.");
            Assert.That(loadedPlant!.PlantPositionId, Is.EqualTo(position.Id));
            Assert.That(loadedPlant.VarietyId, Is.EqualTo(varietyId));
        }
        finally
        {
            // Clean up specifically the test-created entities in reverse dependency order
            try
            {
                context.ChangeTracker.Clear();
                if (plant != null)
                {
                    await context.Database.ExecuteSqlRawAsync("DELETE FROM [Plants] WHERE [Id] = {0}", plant.Id);
                }
                if (position != null)
                {
                    await context.Database.ExecuteSqlRawAsync("DELETE FROM [PlantPositions] WHERE [Id] = {0}", position.Id);
                }
                if (row != null)
                {
                    await context.Database.ExecuteSqlRawAsync("DELETE FROM [PlantingRows] WHERE [Id] = {0}", row.Id);
                }
                if (zone != null)
                {
                    await context.Database.ExecuteSqlRawAsync("DELETE FROM [Zones] WHERE [Id] = {0}", zone.Id);
                }
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [MemberOrchards] WHERE [Id] = {0}", orchardId);
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [Varieties] WHERE [Id] = {0}", varietyId);
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [FruitTypes] WHERE [Id] = {0}", fruitTypeId);
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [RefreshTokens] WHERE [Id] = {0}", baselineTokenId);
                await context.Database.ExecuteSqlRawAsync("DELETE FROM [Users] WHERE [Id] = {0}", baselineUserId);
            }
            finally
            {
                // Restore full schema to latest migration without silent catch
                await lease.ResetAndMigrateAsync();
            }
        }
    }
}
