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
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class Phase1PersistenceIntegrationTests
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
    private static readonly string[] _expectedSetNullTables =
    [
        "Attachments",
        "CareActions",
        "CareTasks",
        "ChangeHistories",
        "DeliveryLots",
        "Findings",
        "InspectionResults",
        "OperationalExpenses"
    ];
    private static readonly string[] _expectedCascadeTables =
    [
        "CampaignItems",
        "CareActions",
        "CarePlanAdjustments",
        "CareTaskPlants",
        "CareTaskWorkers",
        "ContractItems",
        "CropSeasonStages",
        "ExpectedCares",
        "FindingObservations",
        "HarvestGradeQuantities",
        "InputDemands",
        "InputHandoverLines",
        "LifecycleStages",
        "Notifications",
        "PlantPositions",
        "PlantingRows",
        "ProgressUpdates",
        "RefreshTokens",
        "SeasonProductionSummaryGrades",
        "SeasonalCarePlans",
        "SeasonalStages",
        "StageReviews",
        "SupplementaryRequests",
        "SupplierDeliveryLines",
        "SupplyRequestItems",
        "TaskResources",
        // FE-02 AMENDMENT-v0.9: rows owned by a shipment, a return, a contract item or a settlement statement.
        "BuyerReturnLines", "BuyerShipmentLines", "ContractDeliveryTranches", "SettlementDeductions", "SettlementLines"
    ];

    [SetUp]
    public void SetUp()
    {
        _factory = new MigrationTestWebApplicationFactory();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
#if !NAME_KEY_DROP
        try
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE [MemberOrchards] SET [OwnerId] = NULL; DELETE FROM [SeasonProductionSummaryGrades]; DELETE FROM [SeasonProductionSummaries]; DELETE FROM [Notifications]; DELETE FROM [RefreshTokens]; DELETE FROM [Users];");
            var initialiser = scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();
            await initialiser.SeedAsync();
        }
        catch
        {
            // Ignore cleanup errors during teardown
        }
#endif

        await _factory.DisposeAsync();
    }

    [Test]
    public async Task RoundTrip_AllPhase1Entities_ShouldPersistAndReloadCorrectly()
    {
        var testSuffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 10, 20, 10, 30, 0, TimeSpan.Zero);

        Guid fruitTypeId;
        Guid varietyId;
        Guid unitId;
        Guid productId;
        Guid userId;
        Guid orchardId;
        Guid attachmentId;
        Guid notificationId;
        Guid historyId;

        // 1. Arrange & Save
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var fruitType = FruitType.Create($"Fruit_{testSuffix}", "Mô tả loại trái cây");
            context.FruitTypes.Add(fruitType);
            fruitTypeId = fruitType.Id;

            var variety = Variety.Create(fruitTypeId, $"Giống {testSuffix}", "Mô tả giống");
            context.Varieties.Add(variety);
#if !NAME_KEY_DROP
            context.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{testSuffix}");
            context.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VAR_{testSuffix}");
#endif
            varietyId = variety.Id;

            var unit = Unit.Create($"U_{testSuffix}", $"Unit_{testSuffix}", "Đơn vị tính");
            context.Units.Add(unit);
            unitId = unit.Id;

            var product = InputProduct.Create(
                $"Phân bón NPK {testSuffix}",
                "Phân bón vô cơ",
                "Bao 50kg",
                brand: "Đầu Trâu",
                manufacturer: "Bình Điền",
                activeIngredient: "NPK 16-16-8");
            context.InputProducts.Add(product);
            productId = product.Id;

            var user = User.Create($"user_{testSuffix}", $"user_{testSuffix}@hqscare.com", "HashedPass123!", "Nguyen Van A", role: Roles.OrchardOwner);
            context.Users.Add(user);
            userId = user.Id;

            var polygonCoords = new[]
            {
                new Coordinate(105.78, 10.03),
                new Coordinate(105.79, 10.03),
                new Coordinate(105.79, 10.04),
                new Coordinate(105.78, 10.04),
                new Coordinate(105.78, 10.03)
            };
            var polygon = _geometryFactory.CreatePolygon(polygonCoords);

            var orchard = MemberOrchard.Create(
                $"Vườn cây {testSuffix}",
                address: "Ấp 1, Xã Quới Sơn, Huyện Châu Thành, Bến Tre",
                approximateArea: 15420.7500m,
                contactInformation: "0901234567",
                ownerId: userId);

            // Boundary updated post-registration per UC-010/GBR-03
            orchard.UpdateBoundary(polygon);
            context.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            context.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_{testSuffix}");
#endif
            orchardId = orchard.Id;

            var attachment = Attachment.Create(
                "MemberOrchard",
                orchardId,
                FileType.Document,
                DocumentKind.ContractDocument,
                "https://storage.hqscare.com/docs/so_do.pdf",
                "so_do.pdf",
                "application/pdf",
                fileSize: 204800,
                uploadedBy: userId,
                actorType: ActorType.User,
                uploadedAt: now);
            context.Attachments.Add(attachment);
            attachmentId = attachment.Id;

            var notification = Notification.Create(
                userId,
                "InspectionCompleted",
                "Đã hoàn thành kiểm tra thực địa",
                now,
                "MemberOrchard",
                orchardId);
            context.Notifications.Add(notification);
            notificationId = notification.Id;

            var history = ChangeHistory.Create(
                "MemberOrchard",
                orchardId,
                "Update",
                changedFields: "status",
                oldValues: "{}",
                newValues: "{\"status\":\"Active\"}",
                reason: "Khảo sát nghiệm thu",
                changedBy: userId,
                actorType: ActorType.User,
                changedAt: now);
            context.ChangeHistories.Add(history);
            historyId = history.Id;

            await context.SaveChangesAsync();
        }

        // 2. Act & Assert: Reload in fresh scope
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var reloadedFruitType = await context.FruitTypes.Include(f => f.Varieties).FirstOrDefaultAsync(f => f.Id == fruitTypeId);
            Assert.That(reloadedFruitType, Is.Not.Null);
#if NAME_KEY_DROP
            Assert.That(context.Entry(reloadedFruitType!).Property<byte[]>("NormalizedNameKey").CurrentValue,
                Is.EqualTo(NormalizedNameKey.Encode($"Fruit_{testSuffix}")));
#else
            Assert.That(context.Entry(reloadedFruitType!).Property<string>("Code").CurrentValue,
                Is.EqualTo($"FT_{testSuffix.ToUpperInvariant()}"));
#endif
            Assert.That(reloadedFruitType!.Name, Is.EqualTo($"Fruit_{testSuffix}"));
            Assert.That(reloadedFruitType.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(reloadedFruitType.Varieties, Has.Count.EqualTo(1));

            var reloadedProduct = await context.InputProducts.FirstOrDefaultAsync(p => p.Id == productId);
            Assert.That(reloadedProduct, Is.Not.Null);
            Assert.That(reloadedProduct!.ProductName, Is.EqualTo($"Phân bón NPK {testSuffix}"));
            Assert.That(reloadedProduct.Category, Is.EqualTo("Phân bón vô cơ"));
            Assert.That(reloadedProduct.PurchasePackage, Is.EqualTo("Bao 50kg"));
            Assert.That(reloadedProduct.Brand, Is.EqualTo("Đầu Trâu"));
            Assert.That(reloadedProduct.Manufacturer, Is.EqualTo("Bình Điền"));
            Assert.That(reloadedProduct.ActiveIngredient, Is.EqualTo("NPK 16-16-8"));
            Assert.That(reloadedProduct.Status, Is.EqualTo(MasterDataStatus.Active));

            var reloadedOrchard = await context.MemberOrchards.Include(o => o.Owner).FirstOrDefaultAsync(o => o.Id == orchardId);
            Assert.That(reloadedOrchard, Is.Not.Null);
#if NAME_KEY_DROP
            Assert.That(context.Entry(reloadedOrchard!).Property<byte[]>("NormalizedNameKey").CurrentValue,
                Is.EqualTo(NormalizedNameKey.Encode($"Vườn cây {testSuffix}")));
#else
            Assert.That(context.Entry(reloadedOrchard!).Property<string>("OrchardCode").CurrentValue, Is.EqualTo($"VO_{testSuffix.ToUpperInvariant()}"));
#endif
            Assert.That(reloadedOrchard.ApproximateArea, Is.EqualTo(15420.7500m));
            Assert.That(reloadedOrchard.Boundary, Is.Not.Null);
            Assert.That(reloadedOrchard.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(reloadedOrchard.OwnerId, Is.EqualTo(userId));
            Assert.That(reloadedOrchard.Owner!.Email, Is.EqualTo($"user_{testSuffix}@hqscare.com"));

            var reloadedAttachment = await context.Attachments.FirstOrDefaultAsync(a => a.Id == attachmentId);
            Assert.That(reloadedAttachment, Is.Not.Null);
            Assert.That(reloadedAttachment!.FileName, Is.EqualTo("so_do.pdf"));
            Assert.That(reloadedAttachment.FileType, Is.EqualTo(FileType.Document));
            Assert.That(reloadedAttachment.DocumentKind, Is.EqualTo(DocumentKind.ContractDocument));
            Assert.That(reloadedAttachment.ActorType, Is.EqualTo(ActorType.User));

            var reloadedNotification = await context.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId);
            Assert.That(reloadedNotification, Is.Not.Null);
            Assert.That(reloadedNotification!.UserId, Is.EqualTo(userId));
            Assert.That(reloadedNotification.EventType, Is.EqualTo("InspectionCompleted"));
            Assert.That(reloadedNotification.Content, Is.EqualTo("Đã hoàn thành kiểm tra thực địa"));
            Assert.That(reloadedNotification.IsRead, Is.False);
            Assert.That(reloadedNotification.ReferenceRecordType, Is.EqualTo("MemberOrchard"));
            Assert.That(reloadedNotification.ReferenceRecordId, Is.EqualTo(orchardId));

            var reloadedHistory = await context.ChangeHistories.FirstOrDefaultAsync(h => h.Id == historyId);
            Assert.That(reloadedHistory, Is.Not.Null);
            Assert.That(reloadedHistory!.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(reloadedHistory.Reason, Is.EqualTo("Khảo sát nghiệm thu"));
        }
    }

    [Test]
    public async Task UniqueConstraints_ShouldThrowOnDuplicate_CodeOrComposite()
    {
        var testSuffix = Guid.NewGuid().ToString("N")[..8];

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

#if NAME_KEY_DROP
        var ft1 = FruitType.Create($"Fruit {testSuffix}");
        var ft2 = FruitType.Create($"FRUIT  {testSuffix.ToUpperInvariant()}");
        context.FruitTypes.Add(ft1);
        await context.SaveChangesAsync();

        context.FruitTypes.Add(ft2);
        AssertNameKeyConflict(context, "UX_FruitTypes_NormalizedNameKey");
#else
        // 1. FruitType unique Code
        var ft1 = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var ft2 = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        context.FruitTypes.Add(ft1);
        context.Entry(ft1).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_UQ_{testSuffix}");
        await context.SaveChangesAsync();

        context.FruitTypes.Add(ft2);
        context.Entry(ft2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_UQ_{testSuffix}");
        Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync());
#endif
        context.ChangeTracker.Clear();

        // 2. Unit unique Code
        var u1 = Unit.Create($"U_UQ_{testSuffix}", "Kilogram 1");
        var u2 = Unit.Create($"U_UQ_{testSuffix}", "Kilogram 2");
        context.Units.Add(u1);
        await context.SaveChangesAsync();

        context.Units.Add(u2);
        Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync());
        context.ChangeTracker.Clear();

#if NAME_KEY_DROP
        var o1 = MemberOrchard.Create($"Orchard {testSuffix}", "First address");
        var o2 = MemberOrchard.Create($"ORCHARD  {testSuffix.ToUpperInvariant()}", "Second address");
        context.MemberOrchards.Add(o1);
        await context.SaveChangesAsync();

        context.MemberOrchards.Add(o2);
        AssertNameKeyConflict(context, "UX_MemberOrchards_NormalizedNameKey");
        context.ChangeTracker.Clear();

        var ftTarget = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var ftOther = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await context.FruitTypes.AddRangeAsync(ftTarget, ftOther);
        await context.SaveChangesAsync();

        var vr1 = Variety.Create(ftTarget.Id, "Reserved Variety");
        var vrDifferentFruitType = Variety.Create(ftOther.Id, "RESERVED  VARIETY");
        var vrDistinctName = Variety.Create(ftTarget.Id, "Distinct Variety");
        await context.Varieties.AddRangeAsync(vr1, vrDifferentFruitType, vrDistinctName);
        await context.SaveChangesAsync();

        var vrDuplicate = Variety.Create(ftTarget.Id, "RESERVED  VARIETY");
        context.Varieties.Add(vrDuplicate);
        AssertNameKeyConflict(context, "UX_Varieties_FruitTypeId_NormalizedNameKey");
        context.ChangeTracker.Clear();
        Guid[] expectedVarietyIds = [vr1.Id, vrDifferentFruitType.Id, vrDistinctName.Id];
        Assert.That(await context.Varieties.Where(v => v.FruitTypeId == ftTarget.Id || v.FruitTypeId == ftOther.Id)
            .Select(v => v.Id).ToListAsync(), Is.EquivalentTo(expectedVarietyIds));
#else
        // 3. MemberOrchard unique OrchardCode
        var o1LegacyCode = $"VO_UQ_{testSuffix}".Trim().ToUpperInvariant();
        var o1 = MemberOrchard.Create("Vườn 1", "Địa chỉ 1");
        var o2LegacyCode = $"VO_UQ_{testSuffix}".Trim().ToUpperInvariant();
        var o2 = MemberOrchard.Create("Vườn 2", "Địa chỉ 2");
        context.MemberOrchards.Add(o1);
        context.Entry(o1).Property<string>("OrchardCode").CurrentValue = o1LegacyCode;
        await context.SaveChangesAsync();

        context.MemberOrchards.Add(o2);
        context.Entry(o2).Property<string>("OrchardCode").CurrentValue = o2LegacyCode;
        Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync());
        context.ChangeTracker.Clear();

        // 4. Composite unique index: UQ_Varieties_FruitType_Code
        var ftTarget = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        var ftOther = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await context.FruitTypes.AddRangeAsync(ftTarget, ftOther);
        context.Entry(ftTarget).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_VAR_{testSuffix}");
        context.Entry(ftOther).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_VAR2_{testSuffix}");
        await context.SaveChangesAsync();

        var vr1 = Variety.Create(ftTarget.Id, "Giống 1");
        var vrDuplicate = Variety.Create(ftTarget.Id, "Giống 2");
        var vrDifferentFruitType = Variety.Create(ftOther.Id, "Giống 3");

        context.Varieties.Add(vr1);
        context.Entry(vr1).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("VAR_CODE");
        context.Varieties.Add(vrDifferentFruitType);
        context.Entry(vrDifferentFruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("VAR_CODE");
        await context.SaveChangesAsync(); // Different fruit type with same code must succeed

        context.Varieties.Add(vrDuplicate);
        context.Entry(vrDuplicate).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("VAR_CODE");
        Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync()); // Same fruit type with same code fails
        context.ChangeTracker.Clear();
#endif

        // 5. Composite unique index: UQ_InputProducts_Name_Manufacturer
        var prod1 = InputProduct.Create("Phân Hữu Cơ", "Phân bón", "Bao 25kg", manufacturer: $"Công Ty A_{testSuffix}");
        var prodDuplicate = InputProduct.Create("Phân Hữu Cơ", "Phân bón", "Bao 50kg", manufacturer: $"Công Ty A_{testSuffix}");
        var prodDifferentMfr = InputProduct.Create("Phân Hữu Cơ", "Phân bón", "Bao 25kg", manufacturer: $"Công Ty B_{testSuffix}");

        context.InputProducts.Add(prod1);
        context.InputProducts.Add(prodDifferentMfr);
        await context.SaveChangesAsync(); // Same name with different manufacturer must succeed

        context.InputProducts.Add(prodDuplicate);
        Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync()); // Same name and manufacturer fails
        context.ChangeTracker.Clear();
    }

#if NAME_KEY_DROP
    private static void AssertNameKeyConflict(ApplicationDbContext context, string indexName)
    {
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync());
        Assert.That(exception!.InnerException, Is.TypeOf<SqlException>());
        var sqlException = (SqlException)exception.InnerException!;
        Assert.Multiple(() =>
        {
            Assert.That(sqlException.Number, Is.EqualTo(2601).Or.EqualTo(2627));
            Assert.That(sqlException.Message, Does.Contain(indexName));
        });
    }
#endif

    [Test]
    public async Task UniqueConstraint_InputProduct_Name_Manufacturer_NullAndWhitespace_ShouldEnforceUniqueness()
    {
        var testSuffix = Guid.NewGuid().ToString("N")[..8];
        var productName = $"Phân Vi Lượng_{testSuffix}";
        var otherProductName = $"Phân Đạm_{testSuffix}";

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. First product with Manufacturer = null
        var prodNull = InputProduct.Create(productName, "Phân bón", "Gói 1kg", manufacturer: null);
        // 2. Product with different name and Manufacturer = null must succeed
        var prodOtherNameNull = InputProduct.Create(otherProductName, "Phân bón", "Gói 1kg", manufacturer: null);
        // 3. Product with same name but non-null manufacturer must succeed alongside null manufacturer
        var prodSameNameWithMfr = InputProduct.Create(productName, "Phân bón", "Gói 1kg", manufacturer: $"Công Ty Mfr_{testSuffix}");

        await context.InputProducts.AddRangeAsync(prodNull, prodOtherNameNull, prodSameNameWithMfr);
        await context.SaveChangesAsync();

        // 4. Duplicate product with same name and explicit null Manufacturer must be rejected
        var prodDuplicateNull = InputProduct.Create(productName, "Phân bón", "Bao 5kg", manufacturer: null);
        await context.InputProducts.AddAsync(prodDuplicateNull);
        Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync(),
            "Saving two InputProducts with the same name and null manufacturer must throw DbUpdateException.");
        context.ChangeTracker.Clear();

        // 5. Duplicate product with same name and whitespace manufacturer (normalized to null) must also be rejected
        var prodDuplicateWhitespace = InputProduct.Create(productName, "Phân bón", "Bao 10kg", manufacturer: "   ");
        Assert.That(prodDuplicateWhitespace.Manufacturer, Is.Null, "Whitespace manufacturer must be normalized to null.");
        await context.InputProducts.AddAsync(prodDuplicateWhitespace);
        Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync(),
            "Saving two InputProducts with the same name where whitespace manufacturer normalizes to null must throw DbUpdateException.");
        context.ChangeTracker.Clear();
    }

    [Test]
    public async Task CheckConstraints_ShouldRejectInvalidStatusAndEnumStrings()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. CK_MemberOrchards_Status
#if NAME_KEY_DROP
        const string orchardName = "Vườn Test";
        var exOrchard = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO MemberOrchards (Id, OrchardName, Address, Status, NormalizedNameKey)
                VALUES ({Guid.NewGuid()}, {orchardName}, N'Địa chỉ', 'InvalidStatus', {NormalizedNameKey.Encode(orchardName)})
                """));
#elif NAME_KEY_ENFORCE
        const string orchardName = "Vườn Test";
        var exOrchard = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, Status, NormalizedNameKey)
                VALUES ({Guid.NewGuid()}, {$"CHK_{Guid.NewGuid():N}"[..10]}, {orchardName}, N'Địa chỉ', 'InvalidStatus', {NormalizedNameKey.Encode(orchardName)})
                """));
#else
        var exOrchard = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, Status) VALUES ({0}, {1}, {2}, {3}, {4})",
                Guid.NewGuid(), $"CHK_{Guid.NewGuid().ToString("N")[..6]}", "Vườn Test", "Địa chỉ", "InvalidStatus"));
#endif
        Assert.That(exOrchard!.Number, Is.EqualTo(547), "Should violate CK_MemberOrchards_Status");

        // 2. CK_FruitTypes_Status
#if NAME_KEY_DROP
        const string fruitName = "Trái Cây Test";
        var exFruitType = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO FruitTypes (Id, Name, Status, NormalizedNameKey)
                VALUES ({Guid.NewGuid()}, {fruitName}, 'InvalidStatus', {NormalizedNameKey.Encode(fruitName)})
                """));
#elif NAME_KEY_ENFORCE
        const string fruitName = "Trái Cây Test";
        var exFruitType = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO FruitTypes (Id, Code, Name, Status, NormalizedNameKey)
                VALUES ({Guid.NewGuid()}, {$"CHK_{Guid.NewGuid():N}"[..10]}, {fruitName}, 'InvalidStatus', {NormalizedNameKey.Encode(fruitName)})
                """));
#else
        var exFruitType = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO FruitTypes (Id, Code, Name, Status) VALUES ({0}, {1}, {2}, {3})",
                Guid.NewGuid(), $"CHK_{Guid.NewGuid().ToString("N")[..6]}", "Trái Cây Test", "InvalidStatus"));
#endif
        Assert.That(exFruitType!.Number, Is.EqualTo(547), "Should violate CK_FruitTypes_Status");

        // 3. CK_InputProducts_Status
        var exInputProduct = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO InputProducts (Id, ProductName, Category, PurchasePackage, Status) VALUES ({0}, {1}, {2}, {3}, {4})",
                Guid.NewGuid(), $"SP_{Guid.NewGuid().ToString("N")[..6]}", "Phân bón", "Bao 25kg", "InvalidStatus"));
        Assert.That(exInputProduct!.Number, Is.EqualTo(547), "Should violate CK_InputProducts_Status");

        // 4. CK_Attachments_FileType & CK_Attachments_DocumentKind
        var exFileType = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO Attachments (Id, EntityType, EntityId, FileType, DocumentKind, FileUrl, FileName, ContentType, FileSize, ActorType, UploadedAt) VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8}, {9}, {10})",
                Guid.NewGuid(), "MemberOrchard", Guid.NewGuid(), "InvalidFileType", "ContractDocument", "https://url.com", "file.txt", "text/plain", 100, "User", DateTimeOffset.UtcNow));
        Assert.That(exFileType!.Number, Is.EqualTo(547), "Should violate CK_Attachments_FileType");

        var exDocKind = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO Attachments (Id, EntityType, EntityId, FileType, DocumentKind, FileUrl, FileName, ContentType, FileSize, ActorType, UploadedAt) VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8}, {9}, {10})",
                Guid.NewGuid(), "MemberOrchard", Guid.NewGuid(), "Document", "InvalidDocumentKind", "https://url.com", "file.txt", "text/plain", 100, "User", DateTimeOffset.UtcNow));
        Assert.That(exDocKind!.Number, Is.EqualTo(547), "Should violate CK_Attachments_DocumentKind");

        // 5. CK_ChangeHistories_Action
        var exAction = Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO ChangeHistories (Id, EntityType, EntityId, Action, ActorType, ChangedAt) VALUES ({0}, {1}, {2}, {3}, {4}, {5})",
                Guid.NewGuid(), "MemberOrchard", Guid.NewGuid(), "InvalidAction", "User", DateTimeOffset.UtcNow));
        Assert.That(exAction!.Number, Is.EqualTo(547), "Should violate CK_ChangeHistories_Action");
    }

    [Test]
    public async Task FilteredUniqueIndex_MemberOrchardOwnerId_AllowsMultipleNulls_ButForbidsDuplicateNonNull()
    {
        var testSuffix = Guid.NewGuid().ToString("N")[..8];

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Multiple orchards with OwnerId == null: should succeed
        var orchardNull1 = MemberOrchard.Create($"Vườn Chưa Chủ 1 {testSuffix}", "Địa chỉ 1");
        var orchardNull2 = MemberOrchard.Create($"Vườn Chưa Chủ 2 {testSuffix}", "Địa chỉ 2");
        await context.MemberOrchards.AddRangeAsync(orchardNull1, orchardNull2);
#if !NAME_KEY_DROP
        context.Entry(orchardNull1).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_N1_{testSuffix}");
        context.Entry(orchardNull2).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_N2_{testSuffix}");
#endif
        await context.SaveChangesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(orchardNull1.OwnerId, Is.Null);
            Assert.That(orchardNull2.OwnerId, Is.Null);
        });

        // 2. Two orchards with the SAME non-null OwnerId: should throw DbUpdateException (enforcing GBR-12)
        var user = User.Create($"single_owner_{testSuffix}", $"single_owner_{testSuffix}@hqscare.com", "Pass123!", "Owner");
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var orchardOwned1 = MemberOrchard.Create($"Vườn Có Chủ 1 {testSuffix}", "Địa chỉ 1", ownerId: user.Id);
        context.MemberOrchards.Add(orchardOwned1);
#if !NAME_KEY_DROP
        context.Entry(orchardOwned1).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_OWN1_{testSuffix}");
#endif
        await context.SaveChangesAsync();

        var orchardOwned2 = MemberOrchard.Create($"Vườn Có Chủ 2 {testSuffix}", "Địa chỉ 2", ownerId: user.Id);
        context.MemberOrchards.Add(orchardOwned2);
#if !NAME_KEY_DROP
        context.Entry(orchardOwned2).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_OWN2_{testSuffix}");
#endif

        var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync());
        Assert.That(ex!.InnerException, Is.InstanceOf<SqlException>());
        var sqlEx = (SqlException)ex.InnerException!;
        Assert.That(sqlEx.Number, Is.EqualTo(2601).Or.EqualTo(2627));
    }

    [Test]
    public async Task ForeignKeyAndCascadeDeleteBehavior_ShouldEnforceConfiguredRules()
    {
        var testSuffix = Guid.NewGuid().ToString("N")[..8];

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Restrict delete on FruitType when it has Varieties
        var ft = FruitType.Create($"Fruit_Res_{testSuffix}");
        context.FruitTypes.Add(ft);
#if !NAME_KEY_DROP
        context.Entry(ft).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_RES_{testSuffix}");
#endif
        await context.SaveChangesAsync();

        var vr = Variety.Create(ft.Id, "Variety Res");
        context.Varieties.Add(vr);
#if !NAME_KEY_DROP
        context.Entry(vr).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_RES_{testSuffix}");
#endif
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();
        var reloadedFt = await context.FruitTypes.FirstAsync(f => f.Id == ft.Id);
        context.FruitTypes.Remove(reloadedFt);
        var exFt = Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync());
        Assert.That(exFt!.InnerException, Is.InstanceOf<SqlException>());
        Assert.That(((SqlException)exFt.InnerException!).Number, Is.EqualTo(547));
        context.ChangeTracker.Clear();

        // 2. Database Restrict: Cannot delete User if User owns a MemberOrchard
        var ownerUser = User.Create($"restrict_user_{testSuffix}", $"restrict_user_{testSuffix}@hqscare.com", "Pass123!", "Restricted User");
        context.Users.Add(ownerUser);
        await context.SaveChangesAsync();

        var orchard = MemberOrchard.Create($"Vườn Restrict {testSuffix}", "Địa chỉ", ownerId: ownerUser.Id);
        context.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
        context.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_RES_{testSuffix}");
#endif
        await context.SaveChangesAsync();

        Assert.ThrowsAsync<SqlException>(async () =>
            await context.Database.ExecuteSqlRawAsync("DELETE FROM Users WHERE Id = {0}", ownerUser.Id));

        // 3. Database Cascade: Deleting User cascades to Notifications
        var cascadeUser = User.Create($"cascade_user_{testSuffix}", $"cascade_user_{testSuffix}@hqscare.com", "Pass123!", "Cascade User");
        context.Users.Add(cascadeUser);
        await context.SaveChangesAsync();

        var notif = Notification.Create(cascadeUser.Id, "Alert", "Content", DateTimeOffset.UtcNow);
        context.Notifications.Add(notif);
        await context.SaveChangesAsync();

        await context.Database.ExecuteSqlRawAsync("DELETE FROM Users WHERE Id = {0}", cascadeUser.Id);

        var remainingNotif = await context.Notifications.FirstOrDefaultAsync(n => n.Id == notif.Id);
        Assert.That(remainingNotif, Is.Null, "Notification should be deleted via database CASCADE when User is deleted.");
    }

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedSecurityOperationForeignKeys =
    [
        ("FK_ChangeHistories_SecurityOperations_SecurityOperationId", "ChangeHistories", "SecurityOperationId", "SecurityOperations", "Id", "NO_ACTION"),
        ("FK_SecurityOperationEvents_SecurityOperations_OperationId", "SecurityOperationEvents", "OperationId", "SecurityOperations", "Id", "NO_ACTION"),
        ("FK_SecurityOperations_Users_ActorId", "SecurityOperations", "ActorId", "Users", "Id", "NO_ACTION"),
        ("FK_SecurityOperations_Users_TargetUserId", "SecurityOperations", "TargetUserId", "Users", "Id", "NO_ACTION")
    ];

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedWorkerPortalForeignKeys =
    [
        ("FK_WorkerTaskSecurityStates_CareTasks_CareTaskId", "WorkerTaskSecurityStates", "CareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_WorkerPortalSessions_CareTasks_CareTaskId", "WorkerPortalSessions", "CareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_WorkerPortalSessions_Workers_WorkerId", "WorkerPortalSessions", "WorkerId", "Workers", "Id", "NO_ACTION"),
        ("FK_WorkerRejoinAdmissionReservations_CareTasks_CareTaskId", "WorkerRejoinAdmissionReservations", "CareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_WorkerRejoinAdmissionReservations_WorkerPortalSessions_BootstrapSessionId", "WorkerRejoinAdmissionReservations", "BootstrapSessionId", "WorkerPortalSessions", "Id", "NO_ACTION"),
        ("FK_WorkerRejoinRequests_CareTasks_CareTaskId", "WorkerRejoinRequests", "CareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_WorkerRejoinRequests_WorkerRejoinAdmissionReservations_ReservationId", "WorkerRejoinRequests", "ReservationId", "WorkerRejoinAdmissionReservations", "Id", "NO_ACTION"),
        ("FK_WorkerRejoinRequests_Workers_SelectedWorkerId", "WorkerRejoinRequests", "SelectedWorkerId", "Workers", "Id", "NO_ACTION"),
        ("FK_CareTaskCompletionDatasets_CareTasks_CareTaskId", "CareTaskCompletionDatasets", "CareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_CareTaskCompletionProjectionHeads_CareTasks_CareTaskId", "CareTaskCompletionProjectionHeads", "CareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_CareTaskCompletionProjectionHeads_CareTaskCompletionDatasets_CareTaskId_ActiveDatasetId", "CareTaskCompletionProjectionHeads", "CareTaskId,ActiveDatasetId", "CareTaskCompletionDatasets", "CareTaskId,Id", "NO_ACTION"),
        ("FK_CareTaskCompletionProjectionRecords_CareTaskCompletionDatasets_DatasetId", "CareTaskCompletionProjectionRecords", "DatasetId", "CareTaskCompletionDatasets", "Id", "NO_ACTION"),
        ("FK_CareTaskCompletionProjectionPhotos_CareTaskCompletionProjectionRecords_DatasetId_RecordOrdinal", "CareTaskCompletionProjectionPhotos", "DatasetId,RecordOrdinal", "CareTaskCompletionProjectionRecords", "DatasetId,RecordOrdinal", "NO_ACTION"),
        ("FK_CareTaskCompletionProjectionTextChunks_CareTaskCompletionProjectionRecords_DatasetId_RecordOrdinal", "CareTaskCompletionProjectionTextChunks", "DatasetId,RecordOrdinal", "CareTaskCompletionProjectionRecords", "DatasetId,RecordOrdinal", "NO_ACTION"),
        ("FK_WorkerPhotoBindings_Attachments_AttachmentId", "WorkerPhotoBindings", "AttachmentId", "Attachments", "Id", "NO_ACTION"),
        ("FK_WorkerPhotoBindings_CareTasks_CareTaskId", "WorkerPhotoBindings", "CareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_WorkerPhotoBindings_Workers_WorkerId", "WorkerPhotoBindings", "WorkerId", "Workers", "Id", "NO_ACTION"),
        ("FK_WorkerPhotoBindings_WorkerPortalSessions_WorkerSessionId", "WorkerPhotoBindings", "WorkerSessionId", "WorkerPortalSessions", "Id", "NO_ACTION")
    ];

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedWorkerPortalSqlForeignKeyColumns =
        ExpandExpectedSqlForeignKeyColumns(_expectedWorkerPortalForeignKeys).ToArray();

    private static IEnumerable<(string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)>
        ExpandExpectedSqlForeignKeyColumns(
            IEnumerable<(string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)> definitions)
    {
        foreach (var def in definitions)
        {
            var childColumns = def.ChildColumn.Split(',');
            var principalColumns = def.PrincipalColumn.Split(',');
            for (var i = 0; i < childColumns.Length; i++)
            {
                yield return (def.Name, def.ChildTable, childColumns[i], def.PrincipalTable, principalColumns[i], def.Action);
            }
        }
    }

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedFe02ForeignKeys =
    [
        ("FK_StagedUploads_Users_UploadedBy", "StagedUploads", "UploadedBy", "Users", "Id", "NO_ACTION"),
        ("FK_StagedUploads_OutputContracts_TargetContractId", "StagedUploads", "TargetContractId", "OutputContracts", "Id", "NO_ACTION"),
        ("FK_StagedUploads_Attachments_AttachmentId", "StagedUploads", "AttachmentId", "Attachments", "Id", "NO_ACTION"),
        ("FK_Fe02NotificationJobs_Users_OriginalActorId", "Fe02NotificationJobs", "OriginalActorId", "Users", "Id", "NO_ACTION"),
        ("FK_Fe02NotificationRecipients_Fe02NotificationJobs_EventId", "Fe02NotificationRecipients", "EventId", "Fe02NotificationJobs", "EventId", "NO_ACTION"),
        ("FK_Fe02NotificationRecipients_Users_RecipientId", "Fe02NotificationRecipients", "RecipientId", "Users", "Id", "NO_ACTION"),
        ("FK_Fe02NotificationRecipients_Notifications_NotificationId", "Fe02NotificationRecipients", "NotificationId", "Notifications", "Id", "NO_ACTION"),
        ("FK_OutputContracts_Attachments_PrimaryFinalAttachmentId", "OutputContracts", "PrimaryFinalAttachmentId", "Attachments", "Id", "NO_ACTION"),
        // FE-02 AMENDMENT-v0.5 §6 (UC-088): append-only contract amendment log.
        ("FK_ContractAmendments_OutputContracts_OutputContractId", "ContractAmendments", "OutputContractId", "OutputContracts", "Id", "NO_ACTION"),
        ("FK_ContractAmendments_Users_ActorId", "ContractAmendments", "ActorId", "Users", "Id", "NO_ACTION"),
        ("FK_ContractAmendments_Attachments_AppendixAttachmentId", "ContractAmendments", "AppendixAttachmentId", "Attachments", "Id", "NO_ACTION"),
        // FE-02 AMENDMENT-v0.9 §9 (GBR-156): append-only log of removed contract documents.
        ("FK_ContractDocumentRemovals_OutputContracts_OutputContractId", "ContractDocumentRemovals", "OutputContractId", "OutputContracts", "Id", "NO_ACTION"),
        ("FK_ContractDocumentRemovals_Users_RemovedBy", "ContractDocumentRemovals", "RemovedBy", "Users", "Id", "NO_ACTION"),
        ("FK_ContractDocumentRemovals_Attachments_AttachmentId", "ContractDocumentRemovals", "AttachmentId", "Attachments", "Id", "NO_ACTION"),
        ("FK_ContractDocumentRemovals_Attachments_ReplacementAttachmentId", "ContractDocumentRemovals", "ReplacementAttachmentId", "Attachments", "Id", "NO_ACTION"),
        // FE-02 AMENDMENT-v0.8 B4: commitment adjustment requests.
        ("FK_CommitmentAdjustmentRequests_OutputCommitments_OutputCommitmentId", "CommitmentAdjustmentRequests", "OutputCommitmentId", "OutputCommitments", "Id", "NO_ACTION"),
        // FE-02 AMENDMENT-v0.9: shipments, buyer returns, delivery tranches and member settlement.
        ("FK_BuyerShipments_OutputContracts_OutputContractId", "BuyerShipments", "OutputContractId", "OutputContracts", "Id", "NO_ACTION"),
        ("FK_BuyerShipmentLines_BuyerShipments_BuyerShipmentId", "BuyerShipmentLines", "BuyerShipmentId", "BuyerShipments", "Id", "CASCADE"),
        ("FK_BuyerShipmentLines_DeliveryLots_DeliveryLotId", "BuyerShipmentLines", "DeliveryLotId", "DeliveryLots", "Id", "NO_ACTION"),
        ("FK_BuyerReturns_BuyerShipments_BuyerShipmentId", "BuyerReturns", "BuyerShipmentId", "BuyerShipments", "Id", "NO_ACTION"),
        ("FK_BuyerReturnLines_BuyerReturns_BuyerReturnId", "BuyerReturnLines", "BuyerReturnId", "BuyerReturns", "Id", "CASCADE"),
        ("FK_BuyerReturnLines_BuyerShipmentLines_BuyerShipmentLineId", "BuyerReturnLines", "BuyerShipmentLineId", "BuyerShipmentLines", "Id", "NO_ACTION"),
        ("FK_BuyerReturnLines_SettlementStatements_SettlementStatementId", "BuyerReturnLines", "SettlementStatementId", "SettlementStatements", "Id", "NO_ACTION"),
        ("FK_ContractDeliveryTranches_ContractItems_ContractItemId", "ContractDeliveryTranches", "ContractItemId", "ContractItems", "Id", "CASCADE"),
        ("FK_SettlementStatements_OutputContracts_OutputContractId", "SettlementStatements", "OutputContractId", "OutputContracts", "Id", "NO_ACTION"),
        ("FK_SettlementStatements_MemberOrchards_MemberOrchardId", "SettlementStatements", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
        ("FK_SettlementLines_SettlementStatements_SettlementStatementId", "SettlementLines", "SettlementStatementId", "SettlementStatements", "Id", "CASCADE"),
        ("FK_SettlementLines_DeliveryLots_DeliveryLotId", "SettlementLines", "DeliveryLotId", "DeliveryLots", "Id", "NO_ACTION"),
        ("FK_SettlementDeductions_SettlementStatements_SettlementStatementId", "SettlementDeductions", "SettlementStatementId", "SettlementStatements", "Id", "CASCADE"),
        ("FK_SettlementDeductions_InputHandoverLines_InputHandoverLineId", "SettlementDeductions", "InputHandoverLineId", "InputHandoverLines", "Id", "NO_ACTION")
    ];

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedOrchardLayoutVersionForeignKeys =
    [
        ("FK_OrchardLayoutVersions_CropSeasons_CropSeasonId", "OrchardLayoutVersions", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
        ("FK_OrchardLayoutVersions_MemberOrchards_MemberOrchardId", "OrchardLayoutVersions", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
        ("FK_OrchardLayoutVersions_Users_CapturedByUserId", "OrchardLayoutVersions", "CapturedByUserId", "Users", "Id", "NO_ACTION")
    ];

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedCooperativeProtocolForeignKeys =
    [
        ("FK_CareActions_InputProducts_DefaultInputProductId", "CareActions", "DefaultInputProductId", "InputProducts", "Id", "SET_NULL"),
        ("FK_CarePlanAdjustments_Users_ReviewedByUserId", "CarePlanAdjustments", "ReviewedByUserId", "Users", "Id", "NO_ACTION"),
        ("FK_ExpectedCares_Users_AssignedOwnerUserId", "ExpectedCares", "AssignedOwnerUserId", "Users", "Id", "NO_ACTION"),
        ("FK_ProtocolAdoptions_CropSeasons_FirstAppliedCropSeasonId", "ProtocolAdoptions", "FirstAppliedCropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
        ("FK_ProtocolAdoptions_MemberOrchards_MemberOrchardId", "ProtocolAdoptions", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
        ("FK_ProtocolAdoptions_Users_AcknowledgedByUserId", "ProtocolAdoptions", "AcknowledgedByUserId", "Users", "Id", "NO_ACTION"),
        ("FK_ProtocolAdoptions_VarietyLifecycles_VarietyLifecycleId", "ProtocolAdoptions", "VarietyLifecycleId", "VarietyLifecycles", "Id", "NO_ACTION"),
        ("FK_SeasonalCarePlans_ProtocolAdoptions_ProtocolAdoptionId", "SeasonalCarePlans", "ProtocolAdoptionId", "ProtocolAdoptions", "Id", "NO_ACTION"),
        ("FK_SeasonalCarePlans_VarietyLifecycles_VarietyLifecycleId", "SeasonalCarePlans", "VarietyLifecycleId", "VarietyLifecycles", "Id", "NO_ACTION"),
        ("FK_DeliveryHolds_CropSeasons_CropSeasonId", "DeliveryHolds", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
        ("FK_DeliveryHolds_Users_HandlerId", "DeliveryHolds", "HandlerId", "Users", "Id", "NO_ACTION"),
        ("FK_DeliveryHolds_Users_AssignedVerifierId", "DeliveryHolds", "AssignedVerifierId", "Users", "Id", "NO_ACTION"),
        ("FK_ProtocolOrchardScopes_MemberOrchards_MemberOrchardId", "ProtocolOrchardScopes", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
        ("FK_ProtocolOrchardScopes_ProtocolOrchardScopes_ReplacesScopeId", "ProtocolOrchardScopes", "ReplacesScopeId", "ProtocolOrchardScopes", "Id", "NO_ACTION"),
        ("FK_ProtocolOrchardScopes_VarietyLifecycles_VarietyLifecycleId_VarietyId", "ProtocolOrchardScopes", "VarietyLifecycleId,VarietyId", "VarietyLifecycles", "Id,VarietyId", "NO_ACTION"),
        ("FK_VarietyLifecycles_VarietyLifecycles_BaseLifecycleId_VarietyId", "VarietyLifecycles", "BaseLifecycleId,VarietyId", "VarietyLifecycles", "Id,VarietyId", "NO_ACTION"),
        ("FK_VarietyLifecycles_Users_ApprovedByUserId", "VarietyLifecycles", "ApprovedByUserId", "Users", "Id", "NO_ACTION")
    ];

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedPhiEvidenceReleaseForeignKeys =
    [
        ("FK_PhiEvidenceDocuments_CropSeasons_CropSeasonId", "PhiEvidenceDocuments", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceDocuments_DeliveryLots_DeliveryLotId", "PhiEvidenceDocuments", "DeliveryLotId", "DeliveryLots", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceDocuments_InputProducts_InputProductId", "PhiEvidenceDocuments", "InputProductId", "InputProducts", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceDocuments_TaskResources_TaskResourceId", "PhiEvidenceDocuments", "TaskResourceId", "TaskResources", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceDocuments_Varieties_VarietyId", "PhiEvidenceDocuments", "VarietyId", "Varieties", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceDocuments_Zones_ZoneId", "PhiEvidenceDocuments", "ZoneId", "Zones", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceRevisions_PhiEvidenceDocuments_DocumentId", "PhiEvidenceRevisions", "DocumentId", "PhiEvidenceDocuments", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceRevisions_PhiEvidenceRevisions_LabelEvidenceRevisionId", "PhiEvidenceRevisions", "LabelEvidenceRevisionId", "PhiEvidenceRevisions", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceRevisions_Users_ReviewedBy", "PhiEvidenceRevisions", "ReviewedBy", "Users", "Id", "NO_ACTION"),
        ("FK_PhiEvidenceRevisions_Users_SubmittedBy", "PhiEvidenceRevisions", "SubmittedBy", "Users", "Id", "NO_ACTION"),
        ("FK_VerifiedCareOccurrences_CareTasks_VerifiedCareTaskId", "VerifiedCareOccurrences", "VerifiedCareTaskId", "CareTasks", "Id", "NO_ACTION"),
        ("FK_VerifiedCareOccurrences_ExpectedCares_ExpectedCareId", "VerifiedCareOccurrences", "ExpectedCareId", "ExpectedCares", "Id", "NO_ACTION")
    ];

    // FE-05 structured purchase package (SPEC inventory-costing §22.5): optional package-unit FKs, Restrict.
    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedFe05PurchasePackageForeignKeys =
    [
        ("FK_CampaignItems_Units_StockUnitIdSnapshot", "CampaignItems", "StockUnitIdSnapshot", "Units", "Id", "NO_ACTION"),
        ("FK_InputProductUnits_InputProducts_InputProductId", "InputProductUnits", "InputProductId", "InputProducts", "Id", "NO_ACTION"),
        ("FK_InputProductUnits_Units_UnitId", "InputProductUnits", "UnitId", "Units", "Id", "NO_ACTION"),
        ("FK_InventoryItems_Units_PurchasePackageUnitId", "InventoryItems", "PurchasePackageUnitId", "Units", "Id", "NO_ACTION"),
        ("FK_InventoryMovements_Units_PackageUnitId", "InventoryMovements", "PackageUnitId", "Units", "Id", "NO_ACTION")
    ];

    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _expectedProductUnitForeignKeys =
    [
        ("FK_CampaignItems_Units_StockUnitIdSnapshot", "CampaignItems", "StockUnitIdSnapshot", "Units", "Id", "NO_ACTION"),
        ("FK_InputProductUnits_InputProducts_InputProductId", "InputProductUnits", "InputProductId", "InputProducts", "Id", "NO_ACTION"),
        ("FK_InputProductUnits_Units_UnitId", "InputProductUnits", "UnitId", "Units", "Id", "NO_ACTION")
    ];

    private static bool IsProductUnitForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedProductUnitForeignKeys.Contains(definition);

    private static bool IsPhiEvidenceReleaseForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedPhiEvidenceReleaseForeignKeys.Contains(definition);

    private static bool IsOrchardLayoutVersionForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedOrchardLayoutVersionForeignKeys.Contains(definition);

    // SQL Server reports one row per column pair. EF reports the ordered columns of a key together.
    private static readonly (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)[] _protocolSqlColumns =
        _expectedCooperativeProtocolForeignKeys.SelectMany(key => key.ChildColumn.Split(',')
            .Zip(key.PrincipalColumn.Split(','), (child, principal) =>
                (key.Name, key.ChildTable, child, key.PrincipalTable, principal, key.Action))).ToArray();

    private static bool IsCooperativeProtocolForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedCooperativeProtocolForeignKeys.Contains(definition);

    private static bool IsFe05PurchasePackageForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedFe05PurchasePackageForeignKeys.Contains(definition);

    private static bool IsFe02ForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedFe02ForeignKeys.Contains(definition);

    private static bool IsSecurityOperationForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedSecurityOperationForeignKeys.Contains(definition);

    private static bool IsWorkerPortalSqlForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedWorkerPortalSqlForeignKeyColumns.Contains(definition);

    private static bool IsWorkerPortalModelForeignKey(
        (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action) definition)
        => _expectedWorkerPortalForeignKeys.Contains(definition);

    private static (string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)
        GetForeignKeyDefinition(IForeignKey foreignKey)
    {
        var child = StoreObjectIdentifier.Table(foreignKey.DeclaringEntityType.GetTableName()!, foreignKey.DeclaringEntityType.GetSchema());
        var principal = StoreObjectIdentifier.Table(foreignKey.PrincipalEntityType.GetTableName()!, foreignKey.PrincipalEntityType.GetSchema());
        return (foreignKey.GetConstraintName()!, child.Name,
            string.Join(",", foreignKey.Properties.Select(property => property.GetColumnName(child))), principal.Name,
            string.Join(",", foreignKey.PrincipalKey.Properties.Select(property => property.GetColumnName(principal))),
            foreignKey.DeleteBehavior switch
            {
                DeleteBehavior.Cascade => "CASCADE",
                DeleteBehavior.SetNull => "SET_NULL",
                _ => "NO_ACTION"
            });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void SecurityOperationForeignKeyPartition_ChangedIdentity_IsNotExcluded(int component)
    {
        foreach (var definition in _expectedSecurityOperationForeignKeys)
        {
            var changed = definition;
            switch (component)
            {
                case 0: changed.Name += "_Unexpected"; break;
                case 1: changed.ChildTable += "_Unexpected"; break;
                case 2: changed.ChildColumn += "_Unexpected"; break;
                case 3: changed.PrincipalTable += "_Unexpected"; break;
                case 4: changed.PrincipalColumn += "_Unexpected"; break;
                case 5: changed.Action = "CASCADE"; break;
            }

            Assert.That(IsSecurityOperationForeignKey(definition), Is.True);
            Assert.That(IsSecurityOperationForeignKey(changed), Is.False,
                "Only a complete approved identity may leave the historical partition.");
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void Fe02ForeignKeyPartition_ChangedIdentity_IsNotExcluded(int component)
    {
        foreach (var definition in _expectedFe02ForeignKeys)
        {
            var changed = definition;
            switch (component)
            {
                case 0: changed.Name += "_Unexpected"; break;
                case 1: changed.ChildTable += "_Unexpected"; break;
                case 2: changed.ChildColumn += "_Unexpected"; break;
                case 3: changed.PrincipalTable += "_Unexpected"; break;
                case 4: changed.PrincipalColumn += "_Unexpected"; break;
                case 5: changed.Action = definition.Action == "CASCADE" ? "NO_ACTION" : "CASCADE"; break;
            }
            Assert.Multiple(() =>
            {
                Assert.That(IsFe02ForeignKey(definition), Is.True);
                Assert.That(IsFe02ForeignKey(changed), Is.False);
            });
        }
    }

    [Test]
    public async Task DatabaseMetadata_VerifyCascadeDeleteRules_NoUnapprovedCascadePaths()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Query sys.foreign_keys to verify referential delete actions and exact endpoints
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT
                fk.name AS ConstraintName,
                OBJECT_NAME(fk.parent_object_id) AS ChildTable,
                COL_NAME(fkc.parent_object_id, fkc.parent_column_id) AS ChildColumn,
                OBJECT_NAME(fk.referenced_object_id) AS PrincipalTable,
                COL_NAME(fkc.referenced_object_id, fkc.referenced_column_id) AS PrincipalColumn,
                fk.delete_referential_action_desc AS DeleteAction
            FROM sys.foreign_keys fk
            JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id";

        var foreignKeys = new List<(string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)>();
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                foreignKeys.Add((
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5)
                ));
            }
        }

        var expectedForeignKeys = new List<(string Name, string ChildTable, string ChildColumn, string PrincipalTable, string PrincipalColumn, string Action)>
        {
            // CASCADE actions (26)
            ("FK_CampaignItems_InputCampaigns_InputCampaignId", "CampaignItems", "InputCampaignId", "InputCampaigns", "Id", "CASCADE"),
            ("FK_CareActions_SeasonalStages_SeasonalStageId", "CareActions", "SeasonalStageId", "SeasonalStages", "Id", "CASCADE"),
            ("FK_CarePlanAdjustments_SeasonalCarePlans_SeasonalCarePlanId", "CarePlanAdjustments", "SeasonalCarePlanId", "SeasonalCarePlans", "Id", "CASCADE"),
            ("FK_CareTaskPlants_CareTasks_CareTaskId", "CareTaskPlants", "CareTaskId", "CareTasks", "Id", "CASCADE"),
            ("FK_CareTaskWorkers_CareTasks_CareTaskId", "CareTaskWorkers", "CareTaskId", "CareTasks", "Id", "CASCADE"),
            ("FK_ContractItems_OutputContracts_OutputContractId", "ContractItems", "OutputContractId", "OutputContracts", "Id", "CASCADE"),
            ("FK_CropSeasonStages_CropSeasons_CropSeasonId", "CropSeasonStages", "CropSeasonId", "CropSeasons", "Id", "CASCADE"),
            ("FK_ExpectedCares_CropSeasonStages_CropSeasonStageId", "ExpectedCares", "CropSeasonStageId", "CropSeasonStages", "Id", "CASCADE"),
            ("FK_FindingObservations_Findings_FindingId", "FindingObservations", "FindingId", "Findings", "Id", "CASCADE"),
            ("FK_HarvestGradeQuantities_HarvestRecords_HarvestRecordId", "HarvestGradeQuantities", "HarvestRecordId", "HarvestRecords", "Id", "CASCADE"),
            ("FK_InputDemands_CampaignItems_CampaignItemId", "InputDemands", "CampaignItemId", "CampaignItems", "Id", "CASCADE"),
            ("FK_InputHandoverLines_InputHandovers_InputHandoverId", "InputHandoverLines", "InputHandoverId", "InputHandovers", "Id", "CASCADE"),
            ("FK_LifecycleStages_VarietyLifecycles_VarietyLifecycleId", "LifecycleStages", "VarietyLifecycleId", "VarietyLifecycles", "Id", "CASCADE"),
            ("FK_Notifications_Users_UserId", "Notifications", "UserId", "Users", "Id", "CASCADE"),
            ("FK_PlantPositions_PlantingRows_PlantingRowId", "PlantPositions", "PlantingRowId", "PlantingRows", "Id", "CASCADE"),
            ("FK_PlantingRows_Zones_ZoneId", "PlantingRows", "ZoneId", "Zones", "Id", "CASCADE"),
            ("FK_ProgressUpdates_CareTasks_CareTaskId", "ProgressUpdates", "CareTaskId", "CareTasks", "Id", "CASCADE"),
            ("FK_RefreshTokens_Users_UserId", "RefreshTokens", "UserId", "Users", "Id", "CASCADE"),
            ("FK_SeasonProductionSummaryGrades_SeasonProductionSummaries_SeasonProductionSummaryId", "SeasonProductionSummaryGrades", "SeasonProductionSummaryId", "SeasonProductionSummaries", "Id", "CASCADE"),
            ("FK_SeasonalCarePlans_CropSeasons_CropSeasonId", "SeasonalCarePlans", "CropSeasonId", "CropSeasons", "Id", "CASCADE"),
            ("FK_SeasonalStages_LifecycleStages_LifecycleStageId", "SeasonalStages", "LifecycleStageId", "LifecycleStages", "Id", "CASCADE"),
            ("FK_StageReviews_CropSeasonStages_CropSeasonStageId", "StageReviews", "CropSeasonStageId", "CropSeasonStages", "Id", "CASCADE"),
            ("FK_SupplementaryRequests_ContractItems_ContractItemId", "SupplementaryRequests", "ContractItemId", "ContractItems", "Id", "CASCADE"),
            ("FK_SupplierDeliveryLines_SupplierDeliveries_SupplierDeliveryId", "SupplierDeliveryLines", "SupplierDeliveryId", "SupplierDeliveries", "Id", "CASCADE"),
            ("FK_SupplyRequestItems_OrchardSupplyRequests_OrchardSupplyRequestId", "SupplyRequestItems", "OrchardSupplyRequestId", "OrchardSupplyRequests", "Id", "CASCADE"),
            ("FK_TaskResources_CareTasks_CareTaskId", "TaskResources", "CareTaskId", "CareTasks", "Id", "CASCADE"),

            // SET_NULL actions (10)
            ("FK_Attachments_Users_UploadedBy", "Attachments", "UploadedBy", "Users", "Id", "SET_NULL"),
            ("FK_CareTasks_CropSeasons_CropSeasonId", "CareTasks", "CropSeasonId", "CropSeasons", "Id", "SET_NULL"),
            ("FK_CareTasks_Findings_FindingId", "CareTasks", "FindingId", "Findings", "Id", "SET_NULL"),
            ("FK_ChangeHistories_Users_ChangedBy", "ChangeHistories", "ChangedBy", "Users", "Id", "SET_NULL"),
            ("FK_DeliveryLots_HarvestRecords_HarvestRecordId", "DeliveryLots", "HarvestRecordId", "HarvestRecords", "Id", "SET_NULL"),
            ("FK_Findings_InspectionResults_InspectionResultId", "Findings", "InspectionResultId", "InspectionResults", "Id", "SET_NULL"),
            ("FK_InspectionResults_CareActions_PlannedCareActionId", "InspectionResults", "PlannedCareActionId", "CareActions", "Id", "SET_NULL"),
            ("FK_OperationalExpenses_CareTasks_RelatedCareTaskId", "OperationalExpenses", "RelatedCareTaskId", "CareTasks", "Id", "SET_NULL"),
            ("FK_OperationalExpenses_CropSeasons_RelatedCropSeasonId", "OperationalExpenses", "RelatedCropSeasonId", "CropSeasons", "Id", "SET_NULL"),
            ("FK_OperationalExpenses_Zones_RelatedZoneId", "OperationalExpenses", "RelatedZoneId", "Zones", "Id", "SET_NULL"),

            // NO_ACTION / RESTRICT actions (78)
            ("FK_CampaignItems_InputProducts_InputProductId", "CampaignItems", "InputProductId", "InputProducts", "Id", "NO_ACTION"),
            ("FK_CampaignItems_Units_UnitId", "CampaignItems", "UnitId", "Units", "Id", "NO_ACTION"),
            ("FK_CarePlanAdjustments_CareActions_CareActionId", "CarePlanAdjustments", "CareActionId", "CareActions", "Id", "NO_ACTION"),
            ("FK_CarePlanAdjustments_CropSeasonStages_TargetCropSeasonStageId", "CarePlanAdjustments", "TargetCropSeasonStageId", "CropSeasonStages", "Id", "NO_ACTION"),
            ("FK_CareTasks_CropSeasonStages_CropSeasonStageId", "CareTasks", "CropSeasonStageId", "CropSeasonStages", "Id", "NO_ACTION"),
            ("FK_CareTasks_ExpectedCares_ExpectedCareId", "CareTasks", "ExpectedCareId", "ExpectedCares", "Id", "NO_ACTION"),
            ("FK_CareTasks_MemberOrchards_MemberOrchardId", "CareTasks", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_CareTasks_Plants_TargetPlantId", "CareTasks", "TargetPlantId", "Plants", "Id", "NO_ACTION"),
            ("FK_CareTasks_PlantingRows_TargetRowId", "CareTasks", "TargetRowId", "PlantingRows", "Id", "NO_ACTION"),
            ("FK_CareTasks_Zones_TargetZoneId", "CareTasks", "TargetZoneId", "Zones", "Id", "NO_ACTION"),
            ("FK_CareTasks_Users_VerifiedByUserId", "CareTasks", "VerifiedByUserId", "Users", "Id", "NO_ACTION"),
            ("FK_CareTaskPlants_Plants_PlantId", "CareTaskPlants", "PlantId", "Plants", "Id", "NO_ACTION"),
            ("FK_CareTaskWorkers_Workers_WorkerId", "CareTaskWorkers", "WorkerId", "Workers", "Id", "NO_ACTION"),
            ("FK_ContractAllocations_MemberOrchards_MemberOrchardId", "ContractAllocations", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_ContractAllocations_SupplyRequestItems_SupplyRequestItemId", "ContractAllocations", "SupplyRequestItemId", "SupplyRequestItems", "Id", "NO_ACTION"),
            ("FK_ContractItems_FruitTypes_FruitTypeId", "ContractItems", "FruitTypeId", "FruitTypes", "Id", "NO_ACTION"),
            ("FK_ContractItems_Units_UnitId", "ContractItems", "UnitId", "Units", "Id", "NO_ACTION"),
            ("FK_ContractItems_Varieties_VarietyId", "ContractItems", "VarietyId", "Varieties", "Id", "NO_ACTION"),
            ("FK_CropSeasons_VarietyLifecycles_BaselineLifecycleId", "CropSeasons", "BaselineLifecycleId", "VarietyLifecycles", "Id", "NO_ACTION"),
            ("FK_CropSeasons_LifecycleStages_CurrentLifecycleStageId", "CropSeasons", "CurrentLifecycleStageId", "LifecycleStages", "Id", "NO_ACTION"),
            ("FK_CropSeasons_SeasonalStages_InitialSeasonalStageId", "CropSeasons", "InitialSeasonalStageId", "SeasonalStages", "Id", "NO_ACTION"),
            ("FK_CropSeasons_Varieties_VarietyId", "CropSeasons", "VarietyId", "Varieties", "Id", "NO_ACTION"),
            ("FK_CropSeasons_Zones_ZoneId", "CropSeasons", "ZoneId", "Zones", "Id", "NO_ACTION"),
            ("FK_CropSeasonStages_SeasonalStages_SeasonalStageId", "CropSeasonStages", "SeasonalStageId", "SeasonalStages", "Id", "NO_ACTION"),
            ("FK_DeliveryLots_CropSeasons_CropSeasonId", "DeliveryLots", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
            ("FK_DeliveryLots_MemberOrchards_MemberOrchardId", "DeliveryLots", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_DeliveryLots_SupplementaryRequests_SupplementaryRequestId", "DeliveryLots", "SupplementaryRequestId", "SupplementaryRequests", "Id", "NO_ACTION"),
            ("FK_DeliveryLots_SupplyRequestItems_SupplyRequestItemId", "DeliveryLots", "SupplyRequestItemId", "SupplyRequestItems", "Id", "NO_ACTION"),
            ("FK_DeliveryLots_Zones_ZoneId", "DeliveryLots", "ZoneId", "Zones", "Id", "NO_ACTION"),
            ("FK_ExpectedCares_CareActions_CareActionId", "ExpectedCares", "CareActionId", "CareActions", "Id", "NO_ACTION"),
            ("FK_Findings_Plants_AffectedPlantId", "Findings", "AffectedPlantId", "Plants", "Id", "NO_ACTION"),
            ("FK_Findings_PlantingRows_AffectedRowId", "Findings", "AffectedRowId", "PlantingRows", "Id", "NO_ACTION"),
            ("FK_Findings_Zones_AffectedZoneId", "Findings", "AffectedZoneId", "Zones", "Id", "NO_ACTION"),
            ("FK_Findings_MemberOrchards_MemberOrchardId", "Findings", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_HarvestGrades_MemberOrchards_MemberOrchardId", "HarvestGrades", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_HarvestGrades_Varieties_VarietyId", "HarvestGrades", "VarietyId", "Varieties", "Id", "NO_ACTION"),
            ("FK_HarvestGradeQuantities_HarvestGrades_HarvestGradeId", "HarvestGradeQuantities", "HarvestGradeId", "HarvestGrades", "Id", "NO_ACTION"),
            ("FK_HarvestRecords_CropSeasons_CropSeasonId", "HarvestRecords", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
            ("FK_HarvestRecords_Units_MeasurementUnitId", "HarvestRecords", "MeasurementUnitId", "Units", "Id", "NO_ACTION"),
            ("FK_HarvestRecords_Zones_ZoneId", "HarvestRecords", "ZoneId", "Zones", "Id", "NO_ACTION"),
            ("FK_InputDemands_InputCampaigns_InputCampaignId", "InputDemands", "InputCampaignId", "InputCampaigns", "Id", "NO_ACTION"),
            ("FK_InputDemands_MemberOrchards_MemberOrchardId", "InputDemands", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_InputHandovers_InputCampaigns_InputCampaignId", "InputHandovers", "InputCampaignId", "InputCampaigns", "Id", "NO_ACTION"),
            ("FK_InputHandovers_MemberOrchards_MemberOrchardId", "InputHandovers", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_InputHandoverLines_CampaignItems_CampaignItemId", "InputHandoverLines", "CampaignItemId", "CampaignItems", "Id", "NO_ACTION"),
            ("FK_InspectionResults_MemberOrchards_MemberOrchardId", "InspectionResults", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_InspectionResults_Plants_TargetPlantId", "InspectionResults", "TargetPlantId", "Plants", "Id", "NO_ACTION"),
            ("FK_InspectionResults_PlantingRows_TargetRowId", "InspectionResults", "TargetRowId", "PlantingRows", "Id", "NO_ACTION"),
            ("FK_InspectionResults_Zones_TargetZoneId", "InspectionResults", "TargetZoneId", "Zones", "Id", "NO_ACTION"),
            ("FK_InventoryItems_InputProducts_InputProductId", "InventoryItems", "InputProductId", "InputProducts", "Id", "NO_ACTION"),
            ("FK_InventoryItems_MemberOrchards_MemberOrchardId", "InventoryItems", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_InventoryItems_Units_StockUnitId", "InventoryItems", "StockUnitId", "Units", "Id", "NO_ACTION"),
            ("FK_InventoryMovements_InventoryItems_InventoryItemId", "InventoryMovements", "InventoryItemId", "InventoryItems", "Id", "NO_ACTION"),
            ("FK_MemberOrchards_Users_OwnerId", "MemberOrchards", "OwnerId", "Users", "Id", "NO_ACTION"),
            ("FK_OperationalExpenses_MemberOrchards_MemberOrchardId", "OperationalExpenses", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_OrchardSupplyRequests_OutputContracts_OutputContractId", "OrchardSupplyRequests", "OutputContractId", "OutputContracts", "Id", "NO_ACTION"),
            ("FK_OutputCommitments_MemberOrchards_MemberOrchardId", "OutputCommitments", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_OutputCommitments_SupplyRequestItems_SupplyRequestItemId", "OutputCommitments", "SupplyRequestItemId", "SupplyRequestItems", "Id", "NO_ACTION"),
            ("FK_Plants_PlantPositions_PlantPositionId", "Plants", "PlantPositionId", "PlantPositions", "Id", "NO_ACTION"),
            ("FK_Plants_Plants_ReplacesPlantId", "Plants", "ReplacesPlantId", "Plants", "Id", "NO_ACTION"),
            ("FK_Plants_Varieties_VarietyId", "Plants", "VarietyId", "Varieties", "Id", "NO_ACTION"),
            ("FK_ProgressUpdates_Workers_WorkerId", "ProgressUpdates", "WorkerId", "Workers", "Id", "NO_ACTION"),
            ("FK_RevenueTransactions_CropSeasons_CropSeasonId", "RevenueTransactions", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
            ("FK_RevenueTransactions_HarvestGrades_HarvestGradeId", "RevenueTransactions", "HarvestGradeId", "HarvestGrades", "Id", "NO_ACTION"),
            ("FK_RevenueTransactions_Zones_ZoneId", "RevenueTransactions", "ZoneId", "Zones", "Id", "NO_ACTION"),
            ("FK_SeasonOperations_CropSeasons_CropSeasonId", "SeasonOperations", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
            ("FK_SeasonOperations_Users_RecordedBy", "SeasonOperations", "RecordedBy", "Users", "Id", "NO_ACTION"),
            ("FK_SeasonProductionSummaries_CropSeasons_CropSeasonId", "SeasonProductionSummaries", "CropSeasonId", "CropSeasons", "Id", "NO_ACTION"),
            ("FK_SeasonProductionSummaries_Users_PublishedByUserId", "SeasonProductionSummaries", "PublishedByUserId", "Users", "Id", "NO_ACTION"),
            ("FK_SeasonProductionSummaryGrades_HarvestGrades_HarvestGradeId", "SeasonProductionSummaryGrades", "HarvestGradeId", "HarvestGrades", "Id", "NO_ACTION"),
            ("FK_SupplementaryRequests_MemberOrchards_MemberOrchardId", "SupplementaryRequests", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_SupplierDeliveries_InputCampaigns_InputCampaignId", "SupplierDeliveries", "InputCampaignId", "InputCampaigns", "Id", "NO_ACTION"),
            ("FK_SupplierDeliveryLines_CampaignItems_CampaignItemId", "SupplierDeliveryLines", "CampaignItemId", "CampaignItems", "Id", "NO_ACTION"),
            ("FK_SupplyRequestItems_ContractItems_ContractItemId", "SupplyRequestItems", "ContractItemId", "ContractItems", "Id", "NO_ACTION"),
            ("FK_TaskResources_InventoryItems_InventoryItemId", "TaskResources", "InventoryItemId", "InventoryItems", "Id", "NO_ACTION"),
            ("FK_Varieties_FruitTypes_FruitTypeId", "Varieties", "FruitTypeId", "FruitTypes", "Id", "NO_ACTION"),
            ("FK_VarietyLifecycles_Varieties_VarietyId", "VarietyLifecycles", "VarietyId", "Varieties", "Id", "NO_ACTION"),
            ("FK_Workers_MemberOrchards_MemberOrchardId", "Workers", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION"),
            ("FK_Zones_MemberOrchards_MemberOrchardId", "Zones", "MemberOrchardId", "MemberOrchards", "Id", "NO_ACTION")
        };

        // Section 5.3 Step 3: Traverse EF Core Model Metadata foreign keys to ensure no unapproved cascade paths
        var allModelForeignKeys = context.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()).ToList();
        var modelForeignKeys = allModelForeignKeys.Where(fk =>
        {
            var def = GetForeignKeyDefinition(fk);
            return !IsSecurityOperationForeignKey(def)
                && !IsFe02ForeignKey(def)
                && !IsWorkerPortalModelForeignKey(def)
                && !IsOrchardLayoutVersionForeignKey(def)
                && !IsCooperativeProtocolForeignKey(def)
                && !IsPhiEvidenceReleaseForeignKey(def)
                && !IsFe05PurchasePackageForeignKey(def)
                && !IsProductUnitForeignKey(def);
        }).ToList();
        var securityOperationModelForeignKeys = allModelForeignKeys.Where(fk => IsSecurityOperationForeignKey(GetForeignKeyDefinition(fk))).ToList();
        var workerPortalModelForeignKeys = allModelForeignKeys.Where(fk => IsWorkerPortalModelForeignKey(GetForeignKeyDefinition(fk))).ToList();
        var historicalForeignKeys = foreignKeys.Where(fk =>
            !IsSecurityOperationForeignKey(fk)
            && !IsFe02ForeignKey(fk)
            && !IsWorkerPortalSqlForeignKey(fk)
            && !IsOrchardLayoutVersionForeignKey(fk)
            && !_protocolSqlColumns.Contains(fk)
            && !IsPhiEvidenceReleaseForeignKey(fk)
            && !IsFe05PurchasePackageForeignKey(fk)
            && !IsProductUnitForeignKey(fk)).ToList();

        Assert.Multiple(() =>
        {
            // The historical contract stays fixed; independently approved deltas are checked in full, not ignored.
            Assert.That(expectedForeignKeys, Has.Count.EqualTo(115));
            Assert.That(foreignKeys.Where(IsOrchardLayoutVersionForeignKey), Is.EquivalentTo(_expectedOrchardLayoutVersionForeignKeys));
            var orchardLayoutModelForeignKeys = allModelForeignKeys.Where(fk => IsOrchardLayoutVersionForeignKey(GetForeignKeyDefinition(fk))).ToList();
            Assert.That(orchardLayoutModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedOrchardLayoutVersionForeignKeys));

            Assert.That(foreignKeys.Where(fk => _protocolSqlColumns.Contains(fk)), Is.EquivalentTo(_protocolSqlColumns));
            var cooperativeProtocolModelForeignKeys = allModelForeignKeys.Where(fk => IsCooperativeProtocolForeignKey(GetForeignKeyDefinition(fk))).ToList();
            Assert.That(cooperativeProtocolModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedCooperativeProtocolForeignKeys));

            Assert.That(foreignKeys.Where(IsPhiEvidenceReleaseForeignKey), Is.EquivalentTo(_expectedPhiEvidenceReleaseForeignKeys));
            var phiEvidenceReleaseModelForeignKeys = allModelForeignKeys
                .Where(fk => IsPhiEvidenceReleaseForeignKey(GetForeignKeyDefinition(fk))).ToList();
            Assert.That(phiEvidenceReleaseModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedPhiEvidenceReleaseForeignKeys));
            Assert.That(phiEvidenceReleaseModelForeignKeys.Select(fk => fk.DeleteBehavior), Is.All.EqualTo(DeleteBehavior.Restrict));

            Assert.That(foreignKeys.Where(IsFe02ForeignKey), Is.EquivalentTo(_expectedFe02ForeignKeys));
            var fe02ModelForeignKeys = allModelForeignKeys.Where(fk => IsFe02ForeignKey(GetForeignKeyDefinition(fk))).ToList();
            Assert.That(fe02ModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedFe02ForeignKeys));
            Assert.That(foreignKeys.Where(IsSecurityOperationForeignKey), Is.EquivalentTo(_expectedSecurityOperationForeignKeys));
            Assert.That(securityOperationModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedSecurityOperationForeignKeys));
            foreach (var foreignKey in securityOperationModelForeignKeys)
            {
                Assert.That(foreignKey.DeleteBehavior, Is.EqualTo(DeleteBehavior.NoAction));
                Assert.That(foreignKey.IsRequired,
                    Is.EqualTo(foreignKey.DeclaringEntityType.ClrType != typeof(ChangeHistory)));
                Assert.That(foreignKey.DeclaringEntityType.GetIndexes().Any(index =>
                    index.Properties.Take(foreignKey.Properties.Count).SequenceEqual(foreignKey.Properties)), Is.True,
                    "Every security-operation foreign key must have a leading index.");
            }

            Assert.That(foreignKeys.Where(IsWorkerPortalSqlForeignKey), Is.EquivalentTo(_expectedWorkerPortalSqlForeignKeyColumns));
            Assert.That(workerPortalModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedWorkerPortalForeignKeys));
            foreach (var foreignKey in workerPortalModelForeignKeys)
            {
                Assert.That(
                    foreignKey.DeleteBehavior == DeleteBehavior.Restrict ||
                    foreignKey.DeleteBehavior == DeleteBehavior.NoAction,
                    Is.True,
                    $"Worker Portal foreign key '{foreignKey.GetConstraintName()}' must use Restrict/NoAction delete behavior.");
                var hasCoveringIndexOrKey =
                    foreignKey.DeclaringEntityType.GetIndexes().Any(index =>
                        index.Properties.Take(foreignKey.Properties.Count).SequenceEqual(foreignKey.Properties)) ||
                    foreignKey.DeclaringEntityType.GetKeys().Any(key =>
                        key.Properties.Take(foreignKey.Properties.Count).SequenceEqual(foreignKey.Properties));
                Assert.That(hasCoveringIndexOrKey, Is.True,
                    $"Worker Portal foreign key '{foreignKey.GetConstraintName()}' must have a leading index or key.");
            }

            Assert.That(foreignKeys.Where(IsFe05PurchasePackageForeignKey), Is.EquivalentTo(_expectedFe05PurchasePackageForeignKeys));
            var fe05ModelForeignKeys = allModelForeignKeys.Where(fk => IsFe05PurchasePackageForeignKey(GetForeignKeyDefinition(fk))).ToList();
            Assert.That(fe05ModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedFe05PurchasePackageForeignKeys));
            foreach (var foreignKey in fe05ModelForeignKeys)
            {
                Assert.That(foreignKey.DeleteBehavior, Is.EqualTo(DeleteBehavior.Restrict));
                Assert.That(foreignKey.IsRequired, Is.EqualTo(GetForeignKeyDefinition(foreignKey).ChildTable == "InputProductUnits"), foreignKey.GetConstraintName());
                Assert.That(foreignKey.DeclaringEntityType.GetIndexes().Any(index =>
                    index.Properties.Take(foreignKey.Properties.Count).SequenceEqual(foreignKey.Properties)), Is.True,
                    $"FE-05 purchase package foreign key '{foreignKey.GetConstraintName()}' must have a leading index.");
            }

            Assert.That(foreignKeys.Where(IsProductUnitForeignKey), Is.EquivalentTo(_expectedProductUnitForeignKeys));
            var productUnitModelForeignKeys = allModelForeignKeys.Where(fk => IsProductUnitForeignKey(GetForeignKeyDefinition(fk))).ToList();
            Assert.That(productUnitModelForeignKeys.Select(GetForeignKeyDefinition), Is.EquivalentTo(_expectedProductUnitForeignKeys));
            foreach (var foreignKey in productUnitModelForeignKeys)
            {
                Assert.That(foreignKey.DeleteBehavior, Is.EqualTo(DeleteBehavior.Restrict));
            }

            // Verify exact foreign key definitions (name, child endpoint, principal endpoint, delete action)
            Assert.That(historicalForeignKeys, Is.EquivalentTo(expectedForeignKeys),
                "Database foreign keys must exactly match approved endpoints and delete actions.");

            // Verify CASCADE tables list
            var cascadeTables = foreignKeys.Where(fk => fk.Action == "CASCADE").Select(fk => fk.ChildTable).Distinct().ToList();
            Assert.That(cascadeTables, Is.EquivalentTo(_expectedCascadeTables));

            // Verify SET_NULL tables list
            var setNullTables = foreignKeys.Where(fk => fk.Action == "SET_NULL").Select(fk => fk.ChildTable).Distinct().ToList();
            Assert.That(setNullTables, Is.EquivalentTo(_expectedSetNullTables));

            // Verify all model metadata foreign keys have approved delete actions and no unapproved cascade paths
            Assert.That(modelForeignKeys, Has.Count.EqualTo(expectedForeignKeys.Count),
                "Model metadata foreign key count must match approved physical foreign keys count.");

            foreach (var modelFk in modelForeignKeys)
            {
                var constraintName = modelFk.GetConstraintName();
                Assert.That(constraintName, Is.Not.Null.And.Not.Empty);

                var expectedFk = expectedForeignKeys.FirstOrDefault(efk => efk.Name == constraintName);
                Assert.That(expectedFk.Name, Is.EqualTo(constraintName),
                    $"Foreign key '{constraintName}' on '{modelFk.DeclaringEntityType.DisplayName()}' must be in approved foreign keys list.");

                if (expectedFk.Action == "CASCADE")
                {
                    Assert.That(modelFk.DeleteBehavior, Is.EqualTo(DeleteBehavior.Cascade),
                        $"Foreign key '{constraintName}' must have Cascade delete behavior in model.");
                }
                else if (expectedFk.Action == "SET_NULL")
                {
                    Assert.That(modelFk.DeleteBehavior, Is.EqualTo(DeleteBehavior.SetNull),
                        $"Foreign key '{constraintName}' must have SetNull delete behavior in model.");
                }
                else
                {
                    Assert.That(
                        modelFk.DeleteBehavior == DeleteBehavior.Restrict ||
                        modelFk.DeleteBehavior == DeleteBehavior.ClientSetNull ||
                        modelFk.DeleteBehavior == DeleteBehavior.NoAction,
                        Is.True,
                        $"Foreign key '{constraintName}' must have non-cascading delete behavior (Restrict, ClientSetNull, or NoAction) in model.");
                }
            }
        });
    }

    [Test]
    public async Task MigrationUpgrade_FromBaselineSchema_ShouldPreserveDataAndApplyPhase1Tables()
    {
        var uniqueDbSuffix = Guid.NewGuid().ToString("N")[..8];

        await using var context = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(context, "20260929044954_RemoveRefreshTokenCreatedByIp");

        try
        {
            var migrator = context.GetService<IMigrator>();

            // 2. Seed baseline data in Users and RefreshTokens
            var baselineUserId = Guid.NewGuid();
            var baselineEmail = $"baseline_{uniqueDbSuffix}@hqscare.com";
            var baselineTokenId = Guid.NewGuid();
            await context.Database.ExecuteSqlRawAsync(
                @"INSERT INTO Users (Id, Email, PasswordHash, FullName, Role, IsActive, IsDeleted, CreatedAt, RowVersion)
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, DEFAULT)",
                baselineUserId, baselineEmail, "BaselinePass123!", "Baseline User", "Admin", 1, 0, DateTimeOffset.UtcNow);

            await context.Database.ExecuteSqlRawAsync(
                @"INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, SessionId)
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5})",
                baselineTokenId, baselineUserId, "token_hash_value_123", DateTimeOffset.UtcNow.AddDays(7), DateTimeOffset.UtcNow, Guid.NewGuid());

            // 3. Migrate to Phase 1 initial migration (simulating existing applied Phase 1 schema)
            await lease.VerifyAsync(ct);
            await migrator.MigrateAsync("20261020071442_Phase1_MasterData_And_MemberOrchards", ct);
            await lease.VerifyAsync(ct);

            // 4. Seed Phase 1 master data and input product before delta upgrade
            var initialUnit = Unit.Create($"U_UPG_{uniqueDbSuffix}", "Upgrade Unit");
            var initialProduct = InputProduct.Create($"Prod_UPG_{uniqueDbSuffix}", "Phân bón", "Bao 25kg", manufacturer: null);
            await context.Units.AddAsync(initialUnit);
            await context.SaveChangesAsync();
            await HistoricalMigrationDatabase.InsertInputProductAsync(context, initialProduct, ct);

            // 5. Upgrade to latest migration (Phase 1 delta migration for unfiltered unique index)
            await lease.VerifyAsync(ct);
            await context.Database.MigrateAsync(ct);
            await lease.VerifyAsync(ct);

            // 6. Verify baseline user & refresh token data is completely preserved
            context.ChangeTracker.Clear();
            var reloadedUser = await context.Users.Include(u => u.RefreshTokens).FirstOrDefaultAsync(u => u.Id == baselineUserId);

            Assert.Multiple(() =>
            {
                Assert.That(reloadedUser, Is.Not.Null, "Baseline user must still exist after upgrade.");
                Assert.That(reloadedUser!.Email, Is.EqualTo(baselineEmail));
                Assert.That(reloadedUser.Username, Is.Not.Null.And.Not.Empty);
                Assert.That(reloadedUser.Role, Is.EqualTo(Roles.CooperativeRepresentative),
                    "Baseline user role 'Admin' must be migrated to 'CooperativeRepresentative' via Auth Evolution.");
                Assert.That(reloadedUser.IsActive, Is.True);
                Assert.That(reloadedUser.RefreshTokens, Has.Count.EqualTo(1));
                Assert.That(reloadedUser.RefreshTokens.First().Id, Is.EqualTo(baselineTokenId));
                Assert.That(reloadedUser.RefreshTokens.First().TokenHash, Is.EqualTo("token_hash_value_123"));
            });

            // 7. Verify Phase 1 tables & data are preserved in upgraded DB
            var reloadedUnit = await context.Units.FirstOrDefaultAsync(u => u.Id == initialUnit.Id);
            Assert.That(reloadedUnit, Is.Not.Null, "New master data table Units must be functional and data preserved.");

            var reloadedProduct = await context.InputProducts.FirstOrDefaultAsync(p => p.Id == initialProduct.Id);
            Assert.That(reloadedProduct, Is.Not.Null, "Existing Phase 1 InputProduct must be preserved across delta upgrade.");

            // 8. Verify delta migration unfiltered unique index is active: inserting duplicate product with null manufacturer throws
            var duplicateProduct = InputProduct.Create($"Prod_UPG_{uniqueDbSuffix}", "Phân bón", "Gói 1kg", manufacturer: null);
            await context.InputProducts.AddAsync(duplicateProduct);
            Assert.ThrowsAsync<DbUpdateException>(async () => await context.SaveChangesAsync(),
                "After upgrading to delta migration, duplicate product name with null manufacturer must be rejected.");
            context.ChangeTracker.Clear();
        }
        finally
        {
            await lease.ResetAndMigrateAsync();
        }
    }

    [Test]
    public async Task SpatialGeometry_BoundaryPolygon_ShouldRoundTripAndSupportSpatialQueries()
    {
        var testSuffix = Guid.NewGuid().ToString("N")[..8];

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Can Tho region bounding polygon: [105.7, 10.0] to [105.8, 10.1]
        var polygonCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var polygon = _geometryFactory.CreatePolygon(polygonCoords);

        var orchard = MemberOrchard.Create(
            $"Vườn Định Vị Cần Thơ {testSuffix}",
            "Cần Thơ",
            approximateArea: 50000m);
        orchard.UpdateBoundary(polygon);
        context.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
        context.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_GEO_{testSuffix}");
#endif
        await context.SaveChangesAsync();

        // Query spatial containment:
        // Point inside Can Tho region: (105.75, 10.05)
        var insidePoint = _geometryFactory.CreatePoint(new Coordinate(105.75, 10.05));
        var insideOrchards = await context.MemberOrchards
            .Where(o => o.Id == orchard.Id && o.Boundary!.Contains(insidePoint))
            .ToListAsync();
        Assert.That(insideOrchards, Has.Count.EqualTo(1));

        // Point outside: Ho Chi Minh City (106.66, 10.76)
        var outsidePoint = _geometryFactory.CreatePoint(new Coordinate(106.66, 10.76));
        var outsideOrchards = await context.MemberOrchards
            .Where(o => o.Id == orchard.Id && o.Boundary!.Contains(outsidePoint))
            .ToListAsync();
        Assert.That(outsideOrchards, Is.Empty);
    }

    [Test]
    public async Task MigrationAndSchemaVerification_Section53()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. Verify no pending model changes
        await using var expand = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        var hasPendingChanges = expand.Database.HasPendingModelChanges();
        Assert.That(hasPendingChanges, Is.False, "Database model should have zero pending changes after Phase 1 migration.");

        // 2. Verify all foreign keys in the model have a corresponding index covering their FK columns
        var entityTypes = context.Model.GetEntityTypes();
        foreach (var entityType in entityTypes)
        {
            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                var fkProps = foreignKey.Properties;
                var hasCoveringIndex = entityType.GetIndexes().Any(idx =>
                                           idx.Properties.Take(fkProps.Count).SequenceEqual(fkProps)) ||
                                       entityType.GetKeys().Any(key =>
                                           key.Properties.Take(fkProps.Count).SequenceEqual(fkProps));

                Assert.That(
                    hasCoveringIndex,
                    Is.True,
                    $"Foreign key '{foreignKey.GetConstraintName()}' on entity '{entityType.DisplayName()}' must be indexed.");
            }
        }

        // 3. Verify the current User model retains baseline fields and the UC009 credential state.
        var userEntityType = context.Model.FindEntityType(typeof(User));
        Assert.That(userEntityType, Is.Not.Null);
        var userProperties = userEntityType!.GetProperties().Select(p => p.Name).ToList();

        var expectedUserColumns = new[]
        {
            "Id", "Username", "Email", "PasswordHash", "FullName", "PhoneNumber",
            "Role", "IsActive", "IsDeleted", "DeletedAt", "DeletedBy",
            "CreatedAt", "CreatedBy", "ModifiedAt", "ModifiedBy", "RowVersion",
            "MustChangePassword", "HasTemporaryPassword", "TemporaryPasswordConsumed", "LastAuthenticatedSessionId",
            "EmailVerifiedAt"
        };

        Assert.That(userProperties, Is.EquivalentTo(expectedUserColumns), "User properties must match the baseline plus UC009 credential state and email verification.");

        // 4. Verify RefreshTokens table schema matches original baseline columns
        var refreshTokenEntityType = context.Model.FindEntityType(typeof(RefreshToken));
        Assert.That(refreshTokenEntityType, Is.Not.Null);
        var tokenProperties = refreshTokenEntityType!.GetProperties().Select(p => p.Name).ToList();

        var expectedTokenColumns = new[]
        {
            "Id", "CreatedAt", "ExpiresAt", "ReplacedByTokenHash", "RevokedAt", "RowVersion", "SessionId", "TokenHash", "UserId"
        };

        Assert.That(tokenProperties, Is.EquivalentTo(expectedTokenColumns), "RefreshTokens table schema must not be modified in Phase 1.");
    }
}
