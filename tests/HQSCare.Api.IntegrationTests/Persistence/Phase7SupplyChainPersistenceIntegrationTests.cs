using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Constants;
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

/// <summary>
/// Section 5.3 6-Group SQL Persistence and Section 7.3 Integration Test Fixture for Batch 7
/// (FE-01 Input Coordination and FE-02 Output Contract and Fulfillment).
/// COMPILE-ONLY during offline review: DO NOT execute against database.
/// </summary>
[TestFixture]
public class Phase7SupplyChainPersistenceIntegrationTests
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
    private static readonly DateOnly _today = new(2026, 10, 27);
    private static readonly DateTimeOffset _now = new(2026, 10, 27, 8, 0, 0, TimeSpan.FromHours(7));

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

    // The current model maps columns that older migrations do not have yet; seed a legacy contract with its legacy columns only
    // and let EF insert its items.
    public static async Task InsertLegacyContractAsync(ApplicationDbContext db, OutputContract contract, DateTimeOffset createdAt)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO OutputContracts (Id,ContractCode,BuyerName,SigningDate,ExpiryDate,Status,Notes,CreatedAt)
            VALUES ({contract.Id},{contract.ContractCode},{contract.BuyerName},{contract.SigningDate},{contract.ExpiryDate},{(int)contract.Status},{contract.Notes},{createdAt});
            """);
        db.Attach(contract);
        foreach (var item in contract.ContractItems)
        {
            db.Entry(item).State = EntityState.Added;
        }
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
    // Group 1: Fresh Database Migration Verification (§5.3 Group 1)
    // =========================================================================
    [Test]
    public async Task Group1_FreshDatabase_ShouldApplyAllMigrationsIncludingAddSupplyChainModules()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await ResetAndMigrateToAsync(db);

        var pending = await db.Database.GetPendingMigrationsAsync();
        Assert.That(pending, Is.Empty);
    }

    // =========================================================================
    // Group 2: Baseline Auth & Upgrade Path Verification (§5.3 Group 2)
    // =========================================================================
    [Test]
    public async Task Group2_UpgradePath_ShouldPreserveBaselineAuthUsersAndRefreshTokensAcrossMigrations()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Step A: Migrate to baseline auth migration (which predates Username column and uses legacy roles Admin / Customer)
        await ResetAndMigrateToAsync(db, "20260929044954_RemoveRefreshTokenCreatedByIp");

        // Seed baseline users (legacy roles) and active refresh token directly compatible with 20260929 schema
        var baselineAdminId = Guid.NewGuid();
        var baselineCustomerId = Guid.NewGuid();
        var tokenId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var tokenExpiry = _now.AddDays(7);

        await db.Database.ExecuteSqlRawAsync(@"
            INSERT INTO [Users] ([Id], [Email], [FullName], [PasswordHash], [Role], [PhoneNumber], [IsActive], [IsDeleted], [CreatedAt])
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8})",
            baselineAdminId, "admin@hqscare.com", "Coop Admin", "hash123", "Admin", "0901234567", true, false, _now);

        await db.Database.ExecuteSqlRawAsync(@"
            INSERT INTO [Users] ([Id], [Email], [FullName], [PasswordHash], [Role], [PhoneNumber], [IsActive], [IsDeleted], [CreatedAt])
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8})",
            baselineCustomerId, "customer@hqscare.com", "Orchard Customer", "hash456", "Customer", "0909876543", true, false, _now);

        await db.Database.ExecuteSqlRawAsync(@"
            INSERT INTO [RefreshTokens] ([Id], [UserId], [TokenHash], [ExpiresAt], [CreatedAt], [SessionId])
            VALUES ({0}, {1}, {2}, {3}, {4}, {5})",
            tokenId, baselineAdminId, "tokenhash_abc", tokenExpiry, _now, sessionId);

        // Step B: Upgrade to Phase 7 migration (applies Phase1B auth evolution & role transitions)
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261027115632_AddSupplyChainModules");

        // Step C: Verify legacy roles migrated to new roles, username generated, and refresh token session preserved intact
        using (var freshScope = _factory.Services.CreateScope())
        {
            var freshDb = freshScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Project only columns present at this historical migration, not the current User entity.
            var reloadedAdmin = await freshDb.Users.AsNoTracking()
                .Where(u => u.Id == baselineAdminId)
                .Select(u => new
                {
                    u.Role,
                    u.Username,
                    u.Email,
                    RefreshTokens = u.RefreshTokens.Select(t => new
                    {
                        t.TokenHash,
                        t.SessionId,
                        t.ExpiresAt,
                        t.RevokedAt
                    }).ToList()
                })
                .FirstOrDefaultAsync();

            Assert.That(reloadedAdmin, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedAdmin!.Role, Is.EqualTo(Roles.CooperativeRepresentative),
                    "Role 'Admin' must transition to 'CooperativeRepresentative' via migration.");
                Assert.That(reloadedAdmin.Username, Is.EqualTo("admin"),
                    "Active admin must receive deterministic username 'admin'.");
                Assert.That(reloadedAdmin.Email, Is.EqualTo("admin@hqscare.com"));
                Assert.That(reloadedAdmin.RefreshTokens, Has.Count.EqualTo(1));

                var token = reloadedAdmin.RefreshTokens.First();
                Assert.That(token.TokenHash, Is.EqualTo("tokenhash_abc"));
                Assert.That(token.SessionId, Is.EqualTo(sessionId), "RefreshToken SessionId must be preserved.");
                Assert.That(token.ExpiresAt, Is.EqualTo(tokenExpiry), "RefreshToken ExpiresAt must be preserved.");
                Assert.That(token.RevokedAt is null && _now < token.ExpiresAt, Is.True, "Valid refresh token must not drop session.");
            });

            var reloadedCustomer = await freshDb.Users.AsNoTracking()
                .Where(u => u.Id == baselineCustomerId)
                .Select(u => new { u.Role, u.Username, u.Email })
                .FirstOrDefaultAsync();

            Assert.That(reloadedCustomer, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedCustomer!.Role, Is.EqualTo(Roles.OrchardOwner),
                    "Role 'Customer' must transition to 'OrchardOwner' via migration.");
                Assert.That(reloadedCustomer.Username, Is.Not.Null.And.Not.Empty,
                    "Customer must receive generated username.");
                Assert.That(reloadedCustomer.Email, Is.EqualTo("customer@hqscare.com"));
            });
        }

        // Step D: Rollback to prior migration and re-apply in pre-UC038 historical range, then upgrade to latest
        await migrator.MigrateAsync("20261026142318_AddHarvestRevenueAndSummaries");
        await migrator.MigrateAsync("20261027115632_AddSupplyChainModules");
        await migrator.MigrateAsync();

        var pending = await db.Database.GetPendingMigrationsAsync();
        Assert.That(pending, Is.Empty);
    }

    // =========================================================================
    // Group 3: Anti-Cascade Cycles & SQL 1785 Prevention (§5.3 Group 3)
    // =========================================================================
    [Test]
    public async Task Group3_EntityRelations_ShouldPreventCascadeCyclesAndSql1785InBatch7Graph()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await ResetAndMigrateToAsync(db);

        var model = db.Model;

        // 1. Cycle breakers per proposal
        // InputDemand -> InputCampaign must be NoAction
        var demandToCampaign = model.FindEntityType(typeof(InputDemand))!
            .GetForeignKeys()
            .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(InputCampaign));
        Assert.That(demandToCampaign, Is.Not.Null);
        Assert.That(demandToCampaign!.DeleteBehavior, Is.EqualTo(DeleteBehavior.NoAction));

        // DeliveryLot -> HarvestRecord must be SetNull
        var lotToHarvest = model.FindEntityType(typeof(DeliveryLot))!
            .GetForeignKeys()
            .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(HarvestRecord));
        Assert.That(lotToHarvest, Is.Not.Null);
        Assert.That(lotToHarvest!.DeleteBehavior, Is.EqualTo(DeleteBehavior.SetNull));

        // 2. Cross-aggregate relationships must use Restrict (no cascade)
        var crossAggregateFkChecks = new (Type Dependent, Type Principal)[]
        {
            (typeof(ContractAllocation), typeof(SupplyRequestItem)),
            (typeof(ContractAllocation), typeof(MemberOrchard)),
            (typeof(OutputCommitment), typeof(SupplyRequestItem)),
            (typeof(OutputCommitment), typeof(MemberOrchard)),
            (typeof(SupplementaryRequest), typeof(MemberOrchard)),
            (typeof(DeliveryLot), typeof(CropSeason)),
            (typeof(DeliveryLot), typeof(Zone)),
            (typeof(DeliveryLot), typeof(SupplyRequestItem)),
            (typeof(DeliveryLot), typeof(SupplementaryRequest)),
            (typeof(DeliveryLot), typeof(MemberOrchard)),
            (typeof(OrchardSupplyRequest), typeof(OutputContract)),
            (typeof(SupplyRequestItem), typeof(ContractItem)),
            (typeof(InputDemand), typeof(MemberOrchard)),
            (typeof(InputHandover), typeof(InputCampaign)),
            (typeof(InputHandover), typeof(MemberOrchard)),
            (typeof(InputHandoverLine), typeof(CampaignItem)),
            (typeof(SupplierDelivery), typeof(InputCampaign)),
            (typeof(SupplierDeliveryLine), typeof(CampaignItem)),
            (typeof(CampaignItem), typeof(InputProduct)),
            (typeof(CampaignItem), typeof(Unit)),
            (typeof(ContractItem), typeof(FruitType)),
            (typeof(ContractItem), typeof(Unit)),
            (typeof(ContractItem), typeof(Variety))
        };

        foreach (var (dependent, principal) in crossAggregateFkChecks)
        {
            var entityType = model.FindEntityType(dependent);
            Assert.That(entityType, Is.Not.Null, $"Entity type '{dependent.Name}' must exist.");
            var fk = entityType!.GetForeignKeys().FirstOrDefault(f => f.PrincipalEntityType.ClrType == principal);
            Assert.That(fk, Is.Not.Null, $"FK from '{dependent.Name}' to '{principal.Name}' must exist.");
            Assert.That(fk!.DeleteBehavior, Is.EqualTo(DeleteBehavior.Restrict),
                $"Cross-aggregate FK from '{dependent.Name}' to '{principal.Name}' must be Restrict.");
        }

        // 3. Internal aggregate child items and proposal-approved dependent items use Cascade
        var internalChildFkChecks = new (Type Dependent, Type Principal)[]
        {
            (typeof(CampaignItem), typeof(InputCampaign)),
            (typeof(InputDemand), typeof(CampaignItem)),
            (typeof(SupplierDeliveryLine), typeof(SupplierDelivery)),
            (typeof(InputHandoverLine), typeof(InputHandover)),
            (typeof(ContractItem), typeof(OutputContract)),
            (typeof(SupplyRequestItem), typeof(OrchardSupplyRequest)),
            (typeof(SupplementaryRequest), typeof(ContractItem))
        };

        foreach (var (dependent, principal) in internalChildFkChecks)
        {
            var entityType = model.FindEntityType(dependent);
            Assert.That(entityType, Is.Not.Null);
            var fk = entityType!.GetForeignKeys().FirstOrDefault(f => f.PrincipalEntityType.ClrType == principal);
            Assert.That(fk, Is.Not.Null);
            Assert.That(fk!.DeleteBehavior, Is.EqualTo(DeleteBehavior.Cascade),
                $"Internal child FK from '{dependent.Name}' to '{principal.Name}' must be Cascade.");
        }
    }

    // =========================================================================
    // Group 4: All Foreign Keys Have Indexes, 9 Approved Unique Indexes & Decimal Precision (§5.3 Group 4)
    // =========================================================================
    [Test]
    public async Task Group4_ForeignKeysHaveIndexes_9UniqueIndexes_AndDecimalPrecisionRoundTrip()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await ResetAndMigrateToAsync(db);

        var model = db.Model;

        // Check 1: 100% of Foreign Keys have covering indexes
        foreach (var entityType in model.GetEntityTypes())
        {
            var indexes = entityType.GetIndexes().ToList();
            var keys = entityType.GetKeys().ToList();
            foreach (var fk in entityType.GetForeignKeys())
            {
                bool hasCoveringIndex = indexes.Any(idx =>
                                            idx.Properties.Take(fk.Properties.Count).SequenceEqual(fk.Properties)) ||
                                        keys.Any(key =>
                                            key.Properties.Take(fk.Properties.Count).SequenceEqual(fk.Properties));
                Assert.That(hasCoveringIndex, Is.True,
                    $"Entity '{entityType.ClrType.Name}' FK '{string.Join(",", fk.Properties.Select(p => p.Name))}' must have covering index.");
            }
        }

        // Check 2: 9 Approved Unique Business Indexes for Batch 7 (P:21784-21792)
        var batch7UniqueIndexChecks = new (Type EntityType, string[] PropertyNames)[]
        {
            (typeof(CampaignItem), ["InputCampaignId", "InputProductId"]),
            (typeof(InputDemand), ["MemberOrchardId", "CampaignItemId"]),
            (typeof(SupplierDeliveryLine), ["SupplierDeliveryId", "CampaignItemId"]),
            (typeof(InputHandover), ["HandoverCode"]),
            (typeof(InputHandoverLine), ["InputHandoverId", "CampaignItemId"]),
            (typeof(OrchardSupplyRequest), ["RequestCode"]),
            (typeof(OutputCommitment), ["MemberOrchardId", "SupplyRequestItemId"]),
            (typeof(ContractAllocation), ["MemberOrchardId", "SupplyRequestItemId"]),
            (typeof(DeliveryLot), ["LotCode"])
        };

        foreach (var (entityType, propertyNames) in batch7UniqueIndexChecks)
        {
            var et = model.FindEntityType(entityType);
            Assert.That(et, Is.Not.Null, $"Entity type '{entityType.Name}' must exist.");
            var uniqueIndex = et!.GetIndexes().FirstOrDefault(i =>
                i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(propertyNames));
            Assert.That(uniqueIndex, Is.Not.Null,
                $"Entity '{entityType.Name}' must have unique index on ({string.Join(", ", propertyNames)}).");
        }

        // Check 3: Decimal Precision Round-Trip (18,2) Currency and (18,4) Quantities
        var unit = Unit.Create("UNIT-DEC-01", "Decimal Unit");
        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.Units.AddAsync(unit);
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("FT-DEC-01");
        await db.SaveChangesAsync();

        var contract = OutputContract.Create("HD-DECIMAL-RT-01", "Ben Mua RT", _today, _today.AddMonths(3)).Value;
        var item = contract.AddItem(fruitType.Id, unit.Id, "TCVN-99", 12345.6789m, 98765.43m, _today.AddMonths(1)).Value;

        await db.OutputContracts.AddAsync(contract);
        await db.SaveChangesAsync();

        using var readScope = _factory.Services.CreateScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var reloadedContract = await readDb.OutputContracts.AsNoTracking()
            .Include(c => c.ContractItems)
            .FirstOrDefaultAsync(c => c.Id == contract.Id);
        Assert.That(reloadedContract, Is.Not.Null);
        var reloadedItem = reloadedContract!.ContractItems.First();
        Assert.That(reloadedItem.RequiredQuantity, Is.EqualTo(12345.6789m));
        Assert.That(reloadedItem.AgreedUnitPrice, Is.EqualTo(98765.43m));
    }

    // =========================================================================
    // Group 5: No Pending Model Changes & Round-Trip 15 Entities with QC Inspection (§5.3 Group 5)
    // =========================================================================
    [Test]
    public async Task Group5_NoPendingModelChanges_AndRoundTrip15EntitiesWithMassConservationQC()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await ResetAndMigrateToAsync(db);

        // Verification 1: No pending migrations
        var pending = await db.Database.GetPendingMigrationsAsync();
        Assert.That(pending, Is.Empty, "Database must have zero pending migrations after migration.");

        // Verification 2: No model snapshot drift
        bool hasModelChanges = db.Database.HasPendingModelChanges();
        Assert.That(hasModelChanges, Is.False, "Model snapshot must not have differences from the current entity model.");

        // Verification 3: Round-Trip all 15 Batch 7 entities with full principal graph
        // A. Seed Master Data & Spatial Principals
        var unit = Unit.Create("KG-P7", "Kilogram P7");
        var inputProduct = InputProduct.Create("NPK-P7", "Phan bon", "Bao 50kg");
        var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
        await db.Units.AddAsync(unit);
        await db.InputProducts.AddAsync(inputProduct);
        await db.FruitTypes.AddAsync(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("FT-P7");
        await db.SaveChangesAsync();

        var variety = Variety.Create(fruitType.Id, "Xoai Cat Chu P7");
        var orchardLegacyCode = "ORCH-P7-01".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vuon P7", "Tien Giang");
        await db.Varieties.AddAsync(variety);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("VAR-P7");
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        await db.SaveChangesAsync();

        var geom = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
            new Coordinate(106.1, 10.1),
            new Coordinate(106.2, 10.1),
            new Coordinate(106.2, 10.2),
            new Coordinate(106.1, 10.2),
            new Coordinate(106.1, 10.1)
        ]);
        var zoneLegacyCode = "Z-P7-01";
        var zone = Zone.Create(orchard.Id, "Khu P7", geom);
        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, new DateOnly(2026, 1, 1), 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Thu hoach").Value;
        var season = CropSeason.Create(
            zone.Id,
            variety.Id,
            lStage.Id,
            lifecycle.Id,
            sStage.Id,
            "Vu P7 2026",
            new DateOnly(2026, 1, 1),
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        await db.VarietyLifecycles.AddAsync(lifecycle);
        await db.CropSeasons.AddAsync(season);
        await db.SaveChangesAsync();

        // B. Seed 7 FE-01 Entities (Input Coordination)
        // 1. InputCampaign
        var campaign = InputCampaign.Create("Chien dich P7", InputCampaignMode.DemandCollection, "NCC VN", _today.AddMonths(1)).Value;
        // 2. CampaignItem
        var campaignItem = campaign.AddItem(inputProduct.Id, unit.Id, 150000m).Value;
        campaignItem.RecordPurchase(100m, 140000m);
        campaign.Publish(_today);

        // 3. InputDemand
        var demand = InputDemand.Create(campaign.Id, campaignItem.Id, orchard.Id, 100m, _today, campaign).Value;

        // 4. SupplierDelivery
        var delivery = SupplierDelivery.Create(campaign.Id, "DELIV-P7-01", _today, "Giao du 100kg").Value;
        // 5. SupplierDeliveryLine
        var deliveryLine = delivery.AddLine(campaignItem.Id, 100m, campaignItem, 0m, "Line 1").Value;

        // 6. InputHandover
        var handover = InputHandover.Create(campaign.Id, orchard.Id, "HO-P7-01", _today).Value;
        // 7. InputHandoverLine
        var handoverLine = handover.AddLine(campaignItem.Id, 50m, 100m, 100m).Value;

        await db.InputCampaigns.AddAsync(campaign);
        await db.InputDemands.AddAsync(demand);
        await db.SupplierDeliveries.AddAsync(delivery);
        await db.InputHandovers.AddAsync(handover);
        await db.SaveChangesAsync();

        // C. Seed 8 FE-02 Entities (Output Contract & Fulfillment)
        // 8. OutputContract
        var contract = OutputContract.Create("HD-P7-01", "Cong ty XK P7", _today, _today.AddMonths(6)).Value;
        // 9. ContractItem
        var contractItem = contract.AddItem(fruitType.Id, unit.Id, "GlobalGAP", 500m, 35000m, _today.AddMonths(3), variety.Id).Value;

        // 10. OrchardSupplyRequest
        var supplyRequest = OrchardSupplyRequest.Create(contract.Id, "YCCU-P7-01").Value;
        // 11. SupplyRequestItem
        var requestItem = supplyRequest.AddItem(contractItem.Id, 500m, "GlobalGAP", _today.AddDays(10), _today.AddMonths(2)).Value;

        // 12. OutputCommitment
        var commitment = OutputCommitment.Create(orchard.Id, requestItem.Id, 250m, _today, _now, _today.AddDays(10)).Value;
        // 13. ContractAllocation
        var allocation = ContractAllocation.Create(orchard.Id, requestItem.Id, 250m, _today).Value;

        // 14. SupplementaryRequest
        var supplementary = SupplementaryRequest.Create(
            contractItem.Id,
            orchard.Id,
            100m,
            _today,
            _today.AddDays(15),
            acceptedQuantitySoFar: 0m,
            requiredQuantity: 500m,
            responseInformation: "Arrange replacement delivery",
            notes: "Can them hang").Value;

        // 15. DeliveryLot with QC mass conservation inspect
        var deliveryLot = DeliveryLot.Create(
            "LOT-P7-15-01",
            orchard.Id,
            requestItem.Id,
            season.Id,
            zone.Id,
            _today,
            200m,
            _now,
            season,
            zone,
            contract,
            requestItem,
            contractItem,
            "Orchard collection point",
            allocation).Value;

        var inspectResult = deliveryLot.Inspect(180m, 20m, "Dat chuan xuat khau 90%", _now, Guid.NewGuid(), "Loai 1", "Dap nat 20kg");
        Assert.That(inspectResult.IsSuccess, Is.True);

        await db.OutputContracts.AddAsync(contract);
        await db.OrchardSupplyRequests.AddAsync(supplyRequest);
        await db.OutputCommitments.AddAsync(commitment);
        await db.ContractAllocations.AddAsync(allocation);
        await db.SupplementaryRequests.AddAsync(supplementary);
        await db.DeliveryLots.AddAsync(deliveryLot);
        await db.SaveChangesAsync();

        // D. Clean context reload verification with AsNoTracking()
        using var readScope = _factory.Services.CreateScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var reloadedCampaign = await readDb.InputCampaigns.AsNoTracking().Include(c => c.CampaignItems).FirstOrDefaultAsync(c => c.Id == campaign.Id);
        Assert.That(reloadedCampaign, Is.Not.Null);
        Assert.That(reloadedCampaign!.CampaignItems, Has.Count.EqualTo(1));

        var reloadedDemand = await readDb.InputDemands.AsNoTracking().FirstOrDefaultAsync(d => d.Id == demand.Id);
        Assert.That(reloadedDemand, Is.Not.Null);
        Assert.That(reloadedDemand!.RequestedQuantity, Is.EqualTo(100m));

        var reloadedDelivery = await readDb.SupplierDeliveries.AsNoTracking().Include(d => d.SupplierDeliveryLines).FirstOrDefaultAsync(d => d.Id == delivery.Id);
        Assert.That(reloadedDelivery, Is.Not.Null);
        Assert.That(reloadedDelivery!.SupplierDeliveryLines, Has.Count.EqualTo(1));

        var reloadedHandover = await readDb.InputHandovers.AsNoTracking().Include(h => h.InputHandoverLines).FirstOrDefaultAsync(h => h.Id == handover.Id);
        Assert.That(reloadedHandover, Is.Not.Null);
        Assert.That(reloadedHandover!.InputHandoverLines, Has.Count.EqualTo(1));

        var reloadedContract = await readDb.OutputContracts.AsNoTracking().Include(c => c.ContractItems).FirstOrDefaultAsync(c => c.Id == contract.Id);
        Assert.That(reloadedContract, Is.Not.Null);
        Assert.That(reloadedContract!.ContractItems, Has.Count.EqualTo(1));

        var reloadedRequest = await readDb.OrchardSupplyRequests.AsNoTracking().Include(r => r.SupplyRequestItems).FirstOrDefaultAsync(r => r.Id == supplyRequest.Id);
        Assert.That(reloadedRequest, Is.Not.Null);
        Assert.That(reloadedRequest!.SupplyRequestItems, Has.Count.EqualTo(1));

        var reloadedCommitment = await readDb.OutputCommitments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == commitment.Id);
        Assert.That(reloadedCommitment, Is.Not.Null);

        var reloadedAllocation = await readDb.ContractAllocations.AsNoTracking().FirstOrDefaultAsync(a => a.Id == allocation.Id);
        Assert.That(reloadedAllocation, Is.Not.Null);

        var reloadedSupp = await readDb.SupplementaryRequests.AsNoTracking().FirstOrDefaultAsync(s => s.Id == supplementary.Id);
        Assert.That(reloadedSupp, Is.Not.Null);

        var reloadedLot = await readDb.DeliveryLots.AsNoTracking().FirstOrDefaultAsync(l => l.Id == deliveryLot.Id);
        Assert.That(reloadedLot, Is.Not.Null);
        Assert.That(reloadedLot!.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
        Assert.That(reloadedLot.AcceptedQuantity, Is.EqualTo(180m));
        Assert.That(reloadedLot.RejectedQuantity, Is.EqualTo(20m));
    }

    // =========================================================================
    // Group 6: Auth Schema Integrity & Transaction Rollback Test (§5.3 Group 6)
    // =========================================================================
    [Test]
    public async Task Group6_AuthSchemaIntegrity_AndTransactionRollback_ShouldRollbackCleanly()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await ResetAndMigrateToAsync(db);

        var model = db.Model;

        // Verification 1: Auth Schema Integrity
        var userEntityType = model.FindEntityType(typeof(User));
        Assert.That(userEntityType, Is.Not.Null);
        var usernameProp = userEntityType!.FindProperty("Username");
        Assert.That(usernameProp, Is.Not.Null, "Users table must contain Username column.");

        // Filtered unique index on Username WHERE [IsDeleted] = 0
        var usernameIndex = userEntityType.GetIndexes().FirstOrDefault(i =>
            i.IsUnique && i.Properties.Any(p => p.Name == "Username"));
        Assert.That(usernameIndex, Is.Not.Null, "Username must have unique index.");
        Assert.That(usernameIndex!.GetFilter(), Is.EqualTo("[IsDeleted] = 0"),
            "Username unique index must be filtered exactly on [IsDeleted] = 0.");

        // Roles check
        Assert.That(Roles.CooperativeRepresentative, Is.EqualTo("CooperativeRepresentative"));
        Assert.That(Roles.OrchardOwner, Is.EqualTo("OrchardOwner"));

        // RefreshTokens session properties
        var tokenEntityType = model.FindEntityType(typeof(RefreshToken));
        Assert.That(tokenEntityType, Is.Not.Null);
        Assert.That(tokenEntityType!.FindProperty("SessionId"), Is.Not.Null);
        Assert.That(tokenEntityType.FindProperty("ExpiresAt"), Is.Not.Null);

        // Verification 2: Transaction Rollback on Database Error
        var contractId = Guid.NewGuid();
        Exception? caughtFault = null;
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var contract = OutputContract.Create("HD-ROLLBACK-ERR-01", "Ben Mua Err", _today, _today.AddMonths(1), id: contractId).Value;
            await db.OutputContracts.AddAsync(contract);
            var preFaultSaveResult = await db.SaveChangesAsync();
            Assert.That(preFaultSaveResult, Is.GreaterThan(0), "Pre-fault save within transaction must succeed before SQL fault.");

            try
            {
                // Simulate intentional database error to trigger transaction rollback
                await db.Database.ExecuteSqlRawAsync("RAISERROR('Simulated error to trigger rollback', 16, 1)");
                await tx.CommitAsync();
            }
            catch (SqlException ex)
            {
                caughtFault = ex;
                await tx.RollbackAsync();
            }
        }

        Assert.That(caughtFault, Is.Not.Null, "Expected intentional SqlException from RAISERROR was not thrown.");
        Assert.That(caughtFault!.Message, Does.Contain("Simulated error to trigger rollback"),
            "Caught exception must be the intentional SQL fault exception, not a setup failure.");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rolledBackContract = await verifyDb.OutputContracts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contractId);
        Assert.That(rolledBackContract, Is.Null, "Entity added before database error must be rolled back and not exist in database.");
    }
}
