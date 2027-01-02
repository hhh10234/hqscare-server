using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NameKeyBridgeMigratorTests
{
    private const string Baseline = "20261203040419_AddInputCampaignRegistrationDetails";
    private const string Expand = "20261204185103_ExpandNormalizedNameKeys";
    private const string HybridDeleteLayoutVersions = "20261205003004_AddHybridDeleteAndOrchardLayoutVersions";
    private const string CooperativeVietGapProtocolGovernance = "20261205041027_AddCooperativeVietGapProtocolGovernance";
    private const string OutputContractClosure = "20261205091906_AddOutputContractClosure";
    private const string SupplyRequestChanges = "20261205104617_AddSupplyRequestChanges";
    private const string PhiEvidenceMigration = "20261205122720_AddVietGapPhiEvidence";
    private const string MergeStructuredPurchasePackageAfterDevelop = "20261205123141_MergeStructuredPurchasePackageAfterDevelop";
    private const string RestrictVerifiedCareOccurrenceDeletion = "20261205141700_RestrictVerifiedCareOccurrenceDeletion";
    private const string MergeStructuredPurchasePackageAfterDevelopFe02 = "20261205161755_MergeStructuredPurchasePackageAfterDevelopFe02";
    private const string DeliveryLotChanges = "20261205180735_AddDeliveryLotChanges";
    private const string CommitmentChangedNotification = "20261205182801_AddCommitmentChangedNotification";
    private const string ContractAmendments = "20261205185035_AddContractAmendments";
    private const string AddCareTaskPendingScheduling = "20261206104500_AddCareTaskPendingScheduling";
    private const string MergeVietGapGovernanceAfterDevelop = "20261207082625_MergeVietGapGovernanceAfterDevelop";
    private const string SeedCommonInventoryUnits = "20261220090000_SeedCommonInventoryUnits";
    private const string AddSupplyRequestTermsVersion = "20261221100000_AddSupplyRequestTermsVersion";
    private const string AddDeliveryLotReceiptAndDisposition = "20261221100100_AddDeliveryLotReceiptAndDisposition";
    private const string AddAllocationResponseAndAdjustment = "20261221100200_AddAllocationResponseAndAdjustment";

    private static readonly string[] ExpectedMigrations =
    [
        Baseline,
        Expand,
        HybridDeleteLayoutVersions,
        CooperativeVietGapProtocolGovernance,
        OutputContractClosure,
        SupplyRequestChanges,
        PhiEvidenceMigration,
        MergeStructuredPurchasePackageAfterDevelop,
        RestrictVerifiedCareOccurrenceDeletion,
        MergeStructuredPurchasePackageAfterDevelopFe02,
        DeliveryLotChanges,
        CommitmentChangedNotification,
        ContractAmendments,
        AddCareTaskPendingScheduling,
        MergeVietGapGovernanceAfterDevelop,
        SeedCommonInventoryUnits,
        "20261220102143_AddPersonalNotificationSoftDelete",
        "20261220102713_AddCropSeasonCancellationStatus",
        "20261220103331_AddOperationalExpenseVoidAndInspectionVersion",
        "20261220105250_AddFindingCancellationReceiptCorrectionAndSupplementaryVersion",
        "20261220192129_AddInputProductUnitsAndPublicationSnapshot",
        AddSupplyRequestTermsVersion,
        AddDeliveryLotReceiptAndDisposition,
        AddAllocationResponseAndAdjustment,
        "20261222081743_AddBuyerShipmentAndMemberSettlement",
        "20261223062836_ExpandOrchardProtocolScopes",
        "20261223124944_ExpandDeliveryHolds",
        "20261223153240_CreateSeasonOperations",
        "20261223161052_AddContractDocumentRemoval",
        "20261226045614_AllowMultipleOrchardsPerOwner",
        "20261227152659_MergeVietGapDeliveryReceiptModel",
        "20261227163049_MergeVietGapAllocationResponseModel",
        "20261228042143_MergeVietGapSupplyPlanningModel",
        "20261228175709_AddDeliveryLotAgreedPrices",
        "20261228183930_AddCommitmentAdjustmentCancellation",
        "20261231043358_RemoveGradeFromContracts",
        "20261231045312_RemoveHarvestGrades",
        "20270101044047_AddYieldOutlookToCropSeasons",
        "20270102083000_MergeMultipleOrchardsAfterDevelop",
    ];

    private static readonly string[] KeyTables = ["FruitTypes", "MemberOrchards", "PlantingRows", "Varieties", "Zones"];

    [Test]
    public void Migrations_InInitializerAssembly_MatchExpectedSequenceFromBaseline()
    {
        using var context = CreateContext();
        AssertExpectedSequence(context.Database.GetMigrations());
    }

    [Test]
    [Explicit("Run only via the verified disposable SQL runtime harness.")]
    public async Task InitialiseAsync_OnCleanAndBaselineDatabases_AppliesBuiltMigrationsAndPreservesData()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        // The harness supplies an ephemeral credential scoped to its own loopback SQL server, not application configuration.
        var password = Environment.GetEnvironmentVariable("NAME_KEY_DISPOSABLE_SQL_PASSWORD");
        if (!OperatingSystem.IsLinux() || password is null || !password.StartsWith("NameKey!9a", StringComparison.Ordinal)
            || !Guid.TryParseExact(password[10..], "N", out _))
        {
            Assert.Fail("The disposable runtime harness did not supply its test credential.");
        }

        await using var clean = CreateContext(ConnectionString("NameKeyRuntimeClean", password!));
        await using var upgrade = CreateContext(ConnectionString("NameKeyRuntimeUpgrade", password!));
        var migrationIds = clean.Database.GetMigrations().ToArray();
        AssertExpectedSequence(migrationIds);

        await Initializer(clean).InitialiseAsync(ct);
        await VerifyExpandedAsync(clean, migrationIds, ct);
        await Initializer(clean).InitialiseAsync(ct);
        await VerifyExpandedAsync(clean, migrationIds, ct);
        await TestContext.Progress.WriteLineAsync($"RUNTIME_CLEAN=PASS; APPLIED_COUNT={migrationIds.Length}; LAST={migrationIds[^1]}; SECOND_RUN=PASS");

        await upgrade.GetService<IMigrator>().MigrateAsync(Baseline, ct);
        Assert.That(await upgrade.Database.GetPendingMigrationsAsync(ct), Is.EqualTo(ExpectedMigrations.Skip(1)));
        await upgrade.Database.ExecuteSqlRawAsync("""
            INSERT INTO dbo.MemberOrchards (Id, OrchardCode, OrchardName, Address, Boundary)
            VALUES ('CA411E5F-F826-4FEB-A5E6-17D0372FB1CA', 'RUNTIME-BASELINE', N'Runtime orchard', N'Synthetic address',
                    geometry::STGeomFromText('POLYGON ((105 10, 106 10, 106 11, 105 11, 105 10))', 4326));
            """, ct);
        var version = await ReadVersionAsync(upgrade, ct);
        await Initializer(upgrade).InitialiseAsync(ct);
        await VerifyExpandedAsync(upgrade, migrationIds, ct);
        await Initializer(upgrade).InitialiseAsync(ct);
        await VerifyExpandedAsync(upgrade, migrationIds, ct);
        Assert.That(await ReadVersionAsync(upgrade, ct), Is.EqualTo(version));
        var rows = await upgrade.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM dbo.MemberOrchards
            WHERE OrchardCode = 'RUNTIME-BASELINE' AND OrchardName = N'Runtime orchard'
                AND NormalizedNameKey IS NULL AND Boundary.STSrid = 4326
            """).SingleAsync(ct);
        Assert.That(rows, Is.EqualTo(1));
        await TestContext.Progress.WriteLineAsync("RUNTIME_UPGRADE=PASS; BASELINE_MIGRATIONS=APPLIED; ROW_PRESERVED=PASS; SECOND_RUN=PASS");
    }

    private static void AssertExpectedSequence(IEnumerable<string> migrationIds)
    {
        var sequence = migrationIds.SkipWhile(id => id != Baseline).ToArray();
        Assert.That(sequence, Is.EqualTo(ExpectedMigrations));
    }

    private static ApplicationDbContext CreateContext(string? connection = null) => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection, sql => sql.UseNetTopologySuite())
            .Options);

    private static ApplicationDbContextInitialiser Initializer(ApplicationDbContext context) => new(
        context, new PasswordHasher(), new OptionsWrapper<SeedAdminOptions>(new SeedAdminOptions()),
        NullLogger<ApplicationDbContextInitialiser>.Instance);

    private static string ConnectionString(string database, string password) => new SqlConnectionStringBuilder
    {
        DataSource = "tcp:127.0.0.1,1433",
        InitialCatalog = database,
        UserID = "sa",
        Password = password,
        TrustServerCertificate = true,
        ConnectTimeout = 10,
    }.ConnectionString;

    private static Task<string> ReadVersionAsync(ApplicationDbContext context, CancellationToken ct) =>
        context.Database.SqlQuery<string>($"""
            SELECT CONVERT(varchar(16), RowVersion, 2) AS [Value] FROM dbo.MemberOrchards
            WHERE OrchardCode = 'RUNTIME-BASELINE'
            """).SingleAsync(ct);

    private static async Task VerifyExpandedAsync(ApplicationDbContext context, string[] migrationIds, CancellationToken ct)
    {
        Assert.That(await context.Database.GetAppliedMigrationsAsync(ct), Is.EqualTo(migrationIds));
        Assert.That(await context.Database.GetPendingMigrationsAsync(ct), Is.Empty);
        var tables = await context.Database.SqlQuery<string>($"""
            SELECT t.name AS [Value]
            FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id
            JOIN sys.types ty ON ty.user_type_id = c.user_type_id
            WHERE SCHEMA_NAME(t.schema_id) = 'dbo' AND c.name = 'NormalizedNameKey'
                AND ty.name = 'varbinary' AND c.max_length = 1683 AND c.is_nullable = 1 AND c.default_object_id = 0
                AND NOT EXISTS (SELECT 1 FROM sys.index_columns ic WHERE ic.object_id = c.object_id AND ic.column_id = c.column_id)
            """).ToArrayAsync(ct);
        Assert.That(tables, Is.EquivalentTo(KeyTables));
    }
}
