#if NAME_KEY_DROP
using System.Text;
using System.Text.RegularExpressions;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class CatalogCodeDropSchemaGuardTests
{
    private const string BaselineMigration = "20261203040419_AddInputCampaignRegistrationDetails";
    private const string ExpandMigration = "20261204185103_ExpandNormalizedNameKeys";
    private const string HybridDeleteLayoutVersionsMigration = "20261205003004_AddHybridDeleteAndOrchardLayoutVersions";
    private const string CooperativeVietGapProtocolGovernanceMigration = "20261205041027_AddCooperativeVietGapProtocolGovernance";
    private const string PhiEvidenceMigration = "20261205122720_AddVietGapPhiEvidence";
    private const string RestrictVerifiedCareOccurrenceDeletionMigration = "20261205141700_RestrictVerifiedCareOccurrenceDeletion";
    private const string AddCareTaskPendingSchedulingMigration = "20261206104500_AddCareTaskPendingScheduling";
    private const string OutputContractClosureMigration = "20261205091906_AddOutputContractClosure";
    private const string SupplyRequestChangesMigration = "20261205104617_AddSupplyRequestChanges";
    private const string MergeStructuredPurchasePackageAfterDevelopMigration = "20261205123141_MergeStructuredPurchasePackageAfterDevelop";
    private const string MergeStructuredPurchasePackageAfterDevelopFe02Migration = "20261205161755_MergeStructuredPurchasePackageAfterDevelopFe02";
    private const string DeliveryLotChangesMigration = "20261205180735_AddDeliveryLotChanges";
    private const string CommitmentChangedNotificationMigration = "20261205182801_AddCommitmentChangedNotification";
    private const string ContractAmendmentsMigration = "20261205185035_AddContractAmendments";
    private const string MergeVietGapGovernanceAfterDevelopMigration = "20261207082625_MergeVietGapGovernanceAfterDevelop";

    private static readonly string[] ExpectedMigrations =
    [
        BaselineMigration,
        ExpandMigration,
        HybridDeleteLayoutVersionsMigration,
        CooperativeVietGapProtocolGovernanceMigration,
        OutputContractClosureMigration,
        SupplyRequestChangesMigration,
        PhiEvidenceMigration,
        MergeStructuredPurchasePackageAfterDevelopMigration,
        RestrictVerifiedCareOccurrenceDeletionMigration,
        MergeStructuredPurchasePackageAfterDevelopFe02Migration,
        DeliveryLotChangesMigration,
        CommitmentChangedNotificationMigration,
        ContractAmendmentsMigration,
        AddCareTaskPendingSchedulingMigration,
        MergeVietGapGovernanceAfterDevelopMigration,
        "20261220090000_SeedCommonInventoryUnits",
        "20261220102143_AddPersonalNotificationSoftDelete",
        "20261220102713_AddCropSeasonCancellationStatus",
        "20261220103331_AddOperationalExpenseVoidAndInspectionVersion",
        "20261220105250_AddFindingCancellationReceiptCorrectionAndSupplementaryVersion",
        "20261220192129_AddInputProductUnitsAndPublicationSnapshot",
        "20261221100000_AddSupplyRequestTermsVersion",
        "20261221100100_AddDeliveryLotReceiptAndDisposition",
        "20261221100200_AddAllocationResponseAndAdjustment",
        "20261222081743_AddBuyerShipmentAndMemberSettlement",
        "20261223062836_ExpandOrchardProtocolScopes",
        "20261223124944_ExpandDeliveryHolds",
        "20261223153240_CreateSeasonOperations",
        "20261223161052_AddContractDocumentRemoval",
        "20261227152659_MergeVietGapDeliveryReceiptModel",
        "20261227163049_MergeVietGapAllocationResponseModel",
        "20261228042143_MergeVietGapSupplyPlanningModel",
        "20261228175709_AddDeliveryLotAgreedPrices",
        "20261228183930_AddCommitmentAdjustmentCancellation",
        "20261231043358_RemoveGradeFromContracts",
        "20261231045312_RemoveHarvestGrades",
        "20270101044047_AddYieldOutlookToCropSeasons",
    ];

    private static readonly string[] ExpectedV1Tables =
    [
        "dbo.MemberOrchards",
        "dbo.Zones",
        "dbo.PlantingRows",
        "dbo.FruitTypes",
        "dbo.Varieties",
    ];

    private static readonly (string Table, string Column)[] LegacyColumns =
    [
        ("dbo.MemberOrchards", "OrchardCode"),
        ("dbo.Zones", "ZoneCode"),
        ("dbo.PlantingRows", "RowCode"),
        ("dbo.FruitTypes", "Code"),
        ("dbo.Varieties", "Code"),
    ];

    private static readonly (string Table, string IndexName)[] LegacyIndexes =
    [
        ("dbo.MemberOrchards", "IX_MemberOrchards_OrchardCode"),
        ("dbo.Zones", "IX_Zones_MemberOrchardId_ZoneCode"),
        ("dbo.PlantingRows", "IX_PlantingRows_ZoneId_RowCode"),
        ("dbo.FruitTypes", "IX_FruitTypes_Code"),
        ("dbo.Varieties", "UQ_Varieties_FruitType_Code"),
    ];

    private const string ExpectedContract = "NameKeyV1";
    private const string ExpectedDropContract = "CatalogCodeDropV1";
    private const string ExpectedTableHash = "98FE99C3F13B59319A018BC98EC5B84E10D7043198F8F92884480BA73D10AFDB";

    private static readonly (string Table, string IndexName, string KeyColumns)[] V1Indexes =
    [
        ("dbo.MemberOrchards", "UX_MemberOrchards_NormalizedNameKey", "NormalizedNameKey"),
        ("dbo.Zones", "UX_Zones_MemberOrchardId_NormalizedNameKey", "MemberOrchardId,NormalizedNameKey"),
        ("dbo.PlantingRows", "UX_PlantingRows_ZoneId_NormalizedNameKey", "ZoneId,NormalizedNameKey"),
        ("dbo.FruitTypes", "UX_FruitTypes_NormalizedNameKey", "NormalizedNameKey"),
        ("dbo.Varieties", "UX_Varieties_FruitTypeId_NormalizedNameKey", "FruitTypeId,NormalizedNameKey"),
    ];

    [Test]
    public async Task VerifyAsync_WhenDropMetadataAndSchemaAreValid_SucceedsAndIssuesAllGuardQueries()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = CreateValidDropCatalog();
        await using var connection = CreateCatalogConnection(catalog);
        await using var provider = BuildServiceProvider(connection);

        await NameKeyDropStartup.VerifyAsync(provider, ct);

        Assert.Multiple(() =>
        {
            Assert.That(connection.Commands.Any(c => c.CommandText.Contains("__EFMigrationsHistory", StringComparison.Ordinal)), Is.True);
            Assert.That(connection.Commands.Any(c => c.CommandText.Contains("OBJECT_ID(N'dbo.NameKeyReleaseReceipt'", StringComparison.Ordinal)), Is.True);
            Assert.That(connection.Commands.Any(c => c.CommandText.Contains("OBJECT_ID(N'dbo.CatalogCodeDropReceipt'", StringComparison.Ordinal)), Is.True);
            Assert.That(connection.Commands.Any(c => c.CommandText.Contains("FROM sys.columns c", StringComparison.Ordinal)), Is.True);
            Assert.That(connection.Commands.Any(c => c.CommandText.Contains("OBJECT_ID(N'dbo.VerifiedCareOccurrences'", StringComparison.Ordinal)), Is.True);
            Assert.That(connection.Commands.Any(c => c.CommandText.Contains("FROM dbo.NameKeyReleaseReceipt e CROSS JOIN dbo.CatalogCodeDropReceipt d", StringComparison.Ordinal)), Is.True);
        });
    }

    [TestCase(ExpandMigration)]
    [TestCase(PhiEvidenceMigration)]
    [TestCase(RestrictVerifiedCareOccurrenceDeletionMigration)]
    [TestCase(AddCareTaskPendingSchedulingMigration)]
    [TestCase(MergeVietGapGovernanceAfterDevelopMigration)]
    [TestCase(null)]
    public async Task VerifyAsync_WhenMigrationHistoryDoesNotMatchArtifact_ThrowsInvalidOperationException(string? missingMigration)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = CreateValidDropCatalog();
        if (missingMigration is null)
        {
            catalog.AppliedMigrations.Add("20261130000000_UnexpectedDropMigration");
        }
        else
        {
            Assert.That(catalog.AppliedMigrations.Remove(missingMigration), Is.True);
        }

        await using var connection = CreateCatalogConnection(catalog);
        await using var provider = BuildServiceProvider(connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyDropStartup.VerifyAsync(provider, ct));
        Assert.That(ex!.Message, Does.Contain("Expand migration history"));
    }

    [Test]
    public async Task VerifyAsync_WhenPhiEvidenceStorageIsMissing_RejectsTheRelease()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = CreateValidDropCatalog();
        catalog.HasPhiEvidenceTables = false;
        await using var connection = CreateCatalogConnection(catalog);
        await using var provider = BuildServiceProvider(connection);

        var error = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyDropStartup.VerifyAsync(provider, ct));
        Assert.That(error!.Message, Does.Contain("PHI evidence storage tables"));
    }

    [TestCase("MissingEnforceReceiptTable")]
    [TestCase("MissingDropReceiptTable")]
    [TestCase("EmptyEnforceReceiptTable")]
    [TestCase("EmptyDropReceiptTable")]
    [TestCase("DuplicateDropReceiptRow")]
    [TestCase("WrongEnforceReleaseId")]
    [TestCase("WrongDropReleaseId")]
    [TestCase("WrongEnforceContract")]
    [TestCase("WrongDropContract")]
    [TestCase("WrongEnforceTableHash")]
    [TestCase("WrongDropTableHash")]
    public async Task VerifyAsync_WhenReceiptMarkersAreMissingOrInvalid_ThrowsInvalidOperationException(string mutation)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = CreateValidDropCatalog();
        switch (mutation)
        {
            case "MissingEnforceReceiptTable":
                catalog.NameKeyReleaseReceipts = null;
                break;
            case "MissingDropReceiptTable":
                catalog.CatalogCodeDropReceipts = null;
                break;
            case "EmptyEnforceReceiptTable":
                catalog.NameKeyReleaseReceipts!.Clear();
                break;
            case "EmptyDropReceiptTable":
                catalog.CatalogCodeDropReceipts!.Clear();
                break;
            case "DuplicateDropReceiptRow":
                catalog.CatalogCodeDropReceipts!.Add(catalog.CatalogCodeDropReceipts[0] with { ReleaseId = 2 });
                break;
            case "WrongEnforceReleaseId":
                catalog.NameKeyReleaseReceipts![0] = catalog.NameKeyReleaseReceipts[0] with { ReleaseId = 2 };
                break;
            case "WrongDropReleaseId":
                catalog.CatalogCodeDropReceipts![0] = catalog.CatalogCodeDropReceipts[0] with { ReleaseId = 2 };
                break;
            case "WrongEnforceContract":
                catalog.NameKeyReleaseReceipts![0] = catalog.NameKeyReleaseReceipts[0] with { Contract = "NameKeyV0" };
                break;
            case "WrongDropContract":
                catalog.CatalogCodeDropReceipts![0] = catalog.CatalogCodeDropReceipts[0] with { Contract = ExpectedContract };
                break;
            case "WrongEnforceTableHash":
                catalog.NameKeyReleaseReceipts![0] = catalog.NameKeyReleaseReceipts[0] with { TableHash = new byte[32] };
                break;
            case "WrongDropTableHash":
                catalog.CatalogCodeDropReceipts![0] = catalog.CatalogCodeDropReceipts[0] with { TableHash = new byte[32] };
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation), mutation, null);
        }

        await using var connection = CreateCatalogConnection(catalog);
        await using var provider = BuildServiceProvider(connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyDropStartup.VerifyAsync(provider, ct));
        var expectedMessage = mutation is "MissingEnforceReceiptTable" or "MissingDropReceiptTable"
            ? "The Drop API requires the applied catalog code Drop release."
            : "Catalog code Drop release receipts do not match this artifact.";
        Assert.That(ex!.Message, Is.EqualTo(expectedMessage));
    }

    [TestCase("dbo.MemberOrchards", "OrchardCode")]
    [TestCase("dbo.Zones", "ZoneCode")]
    [TestCase("dbo.PlantingRows", "RowCode")]
    [TestCase("dbo.FruitTypes", "Code")]
    [TestCase("dbo.Varieties", "Code")]
    public async Task VerifyAsync_WhenLegacyCodeColumnStillExists_ThrowsInvalidOperationException(
        string tableName, string columnName)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = CreateValidDropCatalog();
        catalog.Columns.Add(new ColumnRow(tableName, columnName, "varchar", 50, IsNullable: false, HasDefault: false, IsComputed: false));

        await using var connection = CreateCatalogConnection(catalog);
        await using var provider = BuildServiceProvider(connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyDropStartup.VerifyAsync(provider, ct));
        Assert.That(ex!.Message, Does.Contain("incomplete or incompatible"));
    }

    [TestCase("dbo.MemberOrchards", "IX_MemberOrchards_OrchardCode")]
    [TestCase("dbo.Zones", "IX_Zones_MemberOrchardId_ZoneCode")]
    [TestCase("dbo.PlantingRows", "IX_PlantingRows_ZoneId_RowCode")]
    [TestCase("dbo.FruitTypes", "IX_FruitTypes_Code")]
    [TestCase("dbo.Varieties", "UQ_Varieties_FruitType_Code")]
    public async Task VerifyAsync_WhenLegacyCodeIndexStillExists_ThrowsInvalidOperationException(
        string tableName, string indexName)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = CreateValidDropCatalog();
        catalog.Indexes.Add(new IndexRow(tableName, indexName, "Code", IndexType: 2, IsUnique: true, IsDisabled: false, HasFilter: false, IsHypothetical: false, IgnoreDupKey: false));

        await using var connection = CreateCatalogConnection(catalog);
        await using var provider = BuildServiceProvider(connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyDropStartup.VerifyAsync(provider, ct));
        Assert.That(ex!.Message, Does.Contain("incomplete or incompatible"));
    }

    [TestCase("Missing_UX_MemberOrchards")]
    [TestCase("Missing_UX_Zones")]
    [TestCase("Missing_UX_PlantingRows")]
    [TestCase("Missing_UX_FruitTypes")]
    [TestCase("Missing_UX_Varieties")]
    [TestCase("NonUnique_UX_FruitTypes")]
    [TestCase("Filtered_UX_MemberOrchards")]
    [TestCase("Disabled_UX_PlantingRows")]
    [TestCase("Hypothetical_UX_Varieties")]
    [TestCase("IgnoreDupKey_UX_Zones")]
    [TestCase("WrongKeyColumns_UX_Zones")]
    [TestCase("ReversedKeyColumns_UX_Varieties")]
    [TestCase("Unique_IX_FruitTypes_Name")]
    [TestCase("Missing_IX_FruitTypes_Name")]
    [TestCase("Nullable_NormalizedNameKey")]
    [TestCase("ShortMaxLength_NormalizedNameKey")]
    [TestCase("Computed_NormalizedNameKey")]
    public async Task VerifyAsync_WhenV1IndexOrNameKeyColumnDeviates_ThrowsInvalidOperationException(string mutation)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var catalog = CreateValidDropCatalog();

        switch (mutation)
        {
            case "Missing_UX_MemberOrchards":
                RemoveIndex(catalog, "UX_MemberOrchards_NormalizedNameKey");
                break;
            case "Missing_UX_Zones":
                RemoveIndex(catalog, "UX_Zones_MemberOrchardId_NormalizedNameKey");
                break;
            case "Missing_UX_PlantingRows":
                RemoveIndex(catalog, "UX_PlantingRows_ZoneId_NormalizedNameKey");
                break;
            case "Missing_UX_FruitTypes":
                RemoveIndex(catalog, "UX_FruitTypes_NormalizedNameKey");
                break;
            case "Missing_UX_Varieties":
                RemoveIndex(catalog, "UX_Varieties_FruitTypeId_NormalizedNameKey");
                break;
            case "NonUnique_UX_FruitTypes":
                MutateIndex(catalog, "UX_FruitTypes_NormalizedNameKey", idx => idx with { IsUnique = false });
                break;
            case "Filtered_UX_MemberOrchards":
                MutateIndex(catalog, "UX_MemberOrchards_NormalizedNameKey", idx => idx with { HasFilter = true });
                break;
            case "Disabled_UX_PlantingRows":
                MutateIndex(catalog, "UX_PlantingRows_ZoneId_NormalizedNameKey", idx => idx with { IsDisabled = true });
                break;
            case "Hypothetical_UX_Varieties":
                MutateIndex(catalog, "UX_Varieties_FruitTypeId_NormalizedNameKey", idx => idx with { IsHypothetical = true });
                break;
            case "IgnoreDupKey_UX_Zones":
                MutateIndex(catalog, "UX_Zones_MemberOrchardId_NormalizedNameKey", idx => idx with { IgnoreDupKey = true });
                break;
            case "WrongKeyColumns_UX_Zones":
                MutateIndex(catalog, "UX_Zones_MemberOrchardId_NormalizedNameKey", idx => idx with { KeyColumns = "NormalizedNameKey" });
                break;
            case "ReversedKeyColumns_UX_Varieties":
                MutateIndex(catalog, "UX_Varieties_FruitTypeId_NormalizedNameKey", idx => idx with { KeyColumns = "NormalizedNameKey,FruitTypeId" });
                break;
            case "Unique_IX_FruitTypes_Name":
                MutateIndex(catalog, "IX_FruitTypes_Name", idx => idx with { IsUnique = true });
                break;
            case "Missing_IX_FruitTypes_Name":
                RemoveIndex(catalog, "IX_FruitTypes_Name");
                break;
            case "Nullable_NormalizedNameKey":
                MutateColumn(catalog, "dbo.Zones", "NormalizedNameKey", col => col with { IsNullable = true });
                break;
            case "ShortMaxLength_NormalizedNameKey":
                MutateColumn(catalog, "dbo.FruitTypes", "NormalizedNameKey", col => col with { MaxLength = 800 });
                break;
            case "Computed_NormalizedNameKey":
                MutateColumn(catalog, "dbo.PlantingRows", "NormalizedNameKey", col => col with { IsComputed = true });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation), mutation, null);
        }

        await using var connection = CreateCatalogConnection(catalog);
        await using var provider = BuildServiceProvider(connection);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await NameKeyDropStartup.VerifyAsync(provider, ct));
        Assert.That(ex!.Message, Does.Contain("incomplete or incompatible"));
    }

    private static void RemoveIndex(DropSchemaCatalog catalog, string indexName) =>
        catalog.Indexes.RemoveAll(idx => idx.IndexName == indexName);

    private static void MutateIndex(DropSchemaCatalog catalog, string indexName, Func<IndexRow, IndexRow> update)
    {
        var i = catalog.Indexes.FindIndex(idx => idx.IndexName == indexName);
        catalog.Indexes[i] = update(catalog.Indexes[i]);
    }

    private static void MutateColumn(DropSchemaCatalog catalog, string tableName, string columnName, Func<ColumnRow, ColumnRow> update)
    {
        var i = catalog.Columns.FindIndex(c => c.TableName == tableName && c.ColumnName == columnName);
        catalog.Columns[i] = update(catalog.Columns[i]);
    }

    private static ServiceProvider BuildServiceProvider(OfflineSqlConnection connection)
    {
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connection, sql => sql.UseNetTopologySuite()));
        return services.BuildServiceProvider();
    }

    private static DropSchemaCatalog CreateValidDropCatalog()
    {
        using var baselineContext = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer("Server=offline-unit-test;Database=HQSCare_OfflineTest;", sql => sql.UseNetTopologySuite())
                .Options);
        var builtMigrations = baselineContext.Database.GetMigrations().ToList();
        Assert.That(builtMigrations.SkipWhile(id => id != BaselineMigration), Is.EqualTo(ExpectedMigrations));

        var hashBytes = Convert.FromHexString(ExpectedTableHash);
        var columns = ExpectedV1Tables
            .Select(table => new ColumnRow(table, "NormalizedNameKey", "varbinary", 1683, IsNullable: false, HasDefault: false, IsComputed: false))
            .ToList();

        var indexes = V1Indexes
            .Select(v1 => new IndexRow(v1.Table, v1.IndexName, v1.KeyColumns, IndexType: 2, IsUnique: true, IsDisabled: false, HasFilter: false, IsHypothetical: false, IgnoreDupKey: false))
            .Append(new IndexRow("dbo.FruitTypes", "IX_FruitTypes_Name", "Name", IndexType: 2, IsUnique: false, IsDisabled: false, HasFilter: false, IsHypothetical: false, IgnoreDupKey: false))
            .ToList();

        return new DropSchemaCatalog(
            builtMigrations,
            columns,
            indexes,
            [new ReceiptRow(1, ExpectedContract, hashBytes)],
            [new ReceiptRow(1, ExpectedDropContract, [.. hashBytes])]);
    }

    private static OfflineSqlConnection CreateCatalogConnection(DropSchemaCatalog catalog) =>
        new(
            scalarHandler: cmd => EvaluateScalar(cmd),
            readerHandler: cmd => EvaluateReader(cmd, catalog));

    private static object EvaluateScalar(ExecutedSqlCommand cmd)
    {
        if (cmd.CommandText.Contains("OBJECT_ID(N'[__EFMigrationsHistory]')", StringComparison.Ordinal))
        {
            return 1;
        }

        return DBNull.Value;
    }

    private static OfflineSqlDataReader EvaluateReader(ExecutedSqlCommand cmd, DropSchemaCatalog catalog)
    {
        if (cmd.CommandText.Contains("FROM [__EFMigrationsHistory]", StringComparison.Ordinal))
        {
            var rows = catalog.AppliedMigrations
                .OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => new object?[] { id, "10.0.12" })
                .ToArray();
            return new OfflineSqlDataReader(["MigrationId", "ProductVersion"], [typeof(string), typeof(string)], rows);
        }

        if (cmd.CommandText.Contains("OBJECT_ID(N'dbo.NameKeyReleaseReceipt', N'U')", StringComparison.Ordinal))
        {
            AssertReceiptTableQuery(cmd, "dbo.NameKeyReleaseReceipt");
            return OfflineSqlDataReader.SingleInt("Value", catalog.NameKeyReleaseReceipts is not null ? 1 : 0);
        }

        if (cmd.CommandText.Contains("OBJECT_ID(N'dbo.CatalogCodeDropReceipt', N'U')", StringComparison.Ordinal))
        {
            AssertReceiptTableQuery(cmd, "dbo.CatalogCodeDropReceipt");
            return OfflineSqlDataReader.SingleInt("Value", catalog.CatalogCodeDropReceipts is not null ? 1 : 0);
        }

        if (cmd.CommandText.Contains("FROM sys.columns c", StringComparison.Ordinal)
            && cmd.CommandText.Contains("UX_Varieties_FruitTypeId_NormalizedNameKey", StringComparison.Ordinal))
        {
            return OfflineSqlDataReader.SingleInt("Value", EvaluateShapePredicate(cmd, catalog));
        }

        if (cmd.CommandText.Contains("OBJECT_ID(N'dbo.PhiEvidenceDocuments', N'U')", StringComparison.Ordinal)
            && cmd.CommandText.Contains("OBJECT_ID(N'dbo.PhiEvidenceRevisions', N'U')", StringComparison.Ordinal))
        {
            AssertGuardQuery(cmd, """
                SELECT CASE WHEN OBJECT_ID(N'dbo.PhiEvidenceDocuments', N'U') IS NOT NULL
                    AND OBJECT_ID(N'dbo.PhiEvidenceRevisions', N'U') IS NOT NULL
                    AND OBJECT_ID(N'dbo.VerifiedCareOccurrences', N'U') IS NOT NULL
                    THEN 1 ELSE 0 END AS [Value]
                """, []);
            return OfflineSqlDataReader.SingleInt("Value", catalog.HasPhiEvidenceTables ? 1 : 0);
        }

        if (cmd.CommandText.Contains("FROM dbo.NameKeyReleaseReceipt e CROSS JOIN dbo.CatalogCodeDropReceipt d", StringComparison.Ordinal))
        {
            return OfflineSqlDataReader.SingleInt("Value", EvaluateReceiptPredicate(cmd, catalog));
        }

        throw new InvalidOperationException($"Unexpected SQL query in schema guard test: {cmd.CommandText}");
    }

    private static int EvaluateShapePredicate(ExecutedSqlCommand cmd, DropSchemaCatalog catalog)
    {
        AssertShapeQuery(cmd);

        var nameKeyCount = catalog.Columns.Count(c =>
            ExpectedV1Tables.Contains(c.TableName, StringComparer.Ordinal)
            && c.ColumnName == "NormalizedNameKey"
            && c.SqlTypeName == "varbinary"
            && c.MaxLength == 1683
            && !c.IsNullable
            && !c.HasDefault
            && !c.IsComputed);
        if (nameKeyCount != 5)
        {
            return 0;
        }

        if (catalog.Columns.Any(c => LegacyColumns.Any(l => l.Table == c.TableName && l.Column == c.ColumnName)))
        {
            return 0;
        }

        if (catalog.Indexes.Any(i => LegacyIndexes.Any(l => l.Table == i.TableName && l.IndexName == i.IndexName)))
        {
            return 0;
        }

        var fruitNameIndexValid = catalog.Indexes.Any(i =>
            i.TableName == "dbo.FruitTypes"
            && i.IndexName == "IX_FruitTypes_Name"
            && i.KeyColumns == "Name"
            && i.IndexType == 2
            && !i.IsUnique
            && !i.IsDisabled
            && !i.HasFilter
            && !i.IsHypothetical
            && !i.IgnoreDupKey);
        if (!fruitNameIndexValid)
        {
            return 0;
        }

        var allV1Valid = V1Indexes.All(expected => catalog.Indexes.Any(i =>
            i.TableName == expected.Table
            && i.IndexName == expected.IndexName
            && i.KeyColumns == expected.KeyColumns
            && i.IndexType == 2
            && i.IsUnique
            && !i.IsDisabled
            && !i.HasFilter
            && !i.IsHypothetical
            && !i.IgnoreDupKey));

        return allV1Valid ? 1 : 0;
    }

    // The transport may simulate a server response only after the actual SQL matches the
    // reviewed predicate. A dropped, inverted or misbound condition must fail the test,
    // not silently inherit the C# catalog evaluator's behavior.
    private static void AssertShapeQuery(ExecutedSqlCommand cmd)
    {
        var tables = string.Join(", ", ExpectedV1Tables.Select(table => $"OBJECT_ID(N'{table}', N'U')"));
        var legacyColumns = string.Join(", ", LegacyColumns.Select(pair => $"(N'{pair.Table}', N'{pair.Column}')"));
        var v1Indexes = string.Join(", ", V1Indexes.Select(index => $"(N'{index.Table}', N'{index.IndexName}', N'{index.KeyColumns}')"));
        var expected = $"""
            SELECT CASE WHEN
                (SELECT COUNT_BIG(*) FROM sys.columns c WHERE c.name = N'NormalizedNameKey'
                    AND c.object_id IN ({tables})
                    AND c.system_type_id = TYPE_ID(N'varbinary') AND c.user_type_id = c.system_type_id AND c.max_length = 1683
                    AND c.is_nullable = @arg0 AND c.default_object_id = 0 AND c.is_computed = 0) = 5
                AND NOT EXISTS (
                    SELECT 1 FROM (VALUES {legacyColumns} ) e(ObjectName, ColumnName)
                    JOIN sys.columns c ON c.object_id = OBJECT_ID(e.ObjectName, N'U') AND c.name = e.ColumnName
                    WHERE @arg1 = 1)
                AND NOT EXISTS (
                    SELECT e.ObjectName, e.IndexName FROM (VALUES
                        (N'dbo.MemberOrchards', N'IX_MemberOrchards_OrchardCode', N'OrchardCode', 1, 1),
                        (N'dbo.Zones', N'IX_Zones_MemberOrchardId_ZoneCode', N'MemberOrchardId,ZoneCode', 1, 1),
                        (N'dbo.PlantingRows', N'IX_PlantingRows_ZoneId_RowCode', N'ZoneId,RowCode', 1, 1),
                        (N'dbo.FruitTypes', N'IX_FruitTypes_Code', N'Code', 1, 1),
                        (N'dbo.Varieties', N'UQ_Varieties_FruitType_Code', N'FruitTypeId,Code', 1, 1),
                        (N'dbo.FruitTypes', N'IX_FruitTypes_Name', N'Name', @arg2, 0)
                    ) e(ObjectName, IndexName, KeyColumns, IsUnique, IsLegacy)
                    WHERE (@arg3 = 1 AND e.IsLegacy = 1 AND EXISTS (
                        SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(e.ObjectName, N'U') AND i.name = e.IndexName))
                    OR ((@arg4 = 0 OR e.IsLegacy = 0) AND NOT EXISTS (
                        SELECT 1 FROM sys.indexes i CROSS APPLY (
                            SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) AS KeyColumns
                            FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                            WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
                        ) keys
                        WHERE i.object_id = OBJECT_ID(e.ObjectName, N'U') AND i.name = e.IndexName AND keys.KeyColumns = e.KeyColumns
                            AND i.type = 2 AND i.is_unique = e.IsUnique AND i.is_disabled = 0 AND i.has_filter = 0
                            AND i.is_hypothetical = 0 AND i.ignore_dup_key = 0)))
                AND NOT EXISTS (
                    SELECT e.ObjectName, e.IndexName FROM (VALUES {v1Indexes} ) e(ObjectName, IndexName, KeyColumns)
                    OUTER APPLY (SELECT i.index_id, i.type, i.is_unique, i.is_disabled, i.has_filter, i.is_hypothetical, i.ignore_dup_key,
                        (SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal)
                            FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                            WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) AS KeyColumns
                        FROM sys.indexes i WHERE i.object_id = OBJECT_ID(e.ObjectName, N'U') AND i.name = e.IndexName) actual
                    WHERE (@arg5 = 0 AND actual.index_id IS NOT NULL)
                        OR (@arg6 = 1 AND (actual.index_id IS NULL OR actual.type <> 2 OR actual.is_unique <> 1
                            OR actual.is_disabled <> 0 OR actual.has_filter <> 0 OR actual.is_hypothetical <> 0 OR actual.ignore_dup_key <> 0
                            OR actual.KeyColumns IS NULL OR actual.KeyColumns <> e.KeyColumns)))
                THEN 1 ELSE 0 END AS [Value]
            """;
        AssertGuardQuery(cmd, expected, [false, true, false, true, true, true, true]);
    }

    private static void AssertReceiptTableQuery(ExecutedSqlCommand cmd, string table) =>
        AssertGuardQuery(cmd, $"SELECT CASE WHEN OBJECT_ID(N'{table}', N'U') IS NULL THEN 0 ELSE 1 END AS [Value]", []);

    private static void AssertGuardQuery(ExecutedSqlCommand cmd, string expected, object[] expectedParameters)
    {
        Assert.That(cmd.Parameters.Select(p => p.Value).ToArray(), Is.EqualTo(expectedParameters), "Guard SQL parameter values differ.");

        // EF wraps scalar SQL for SingleAsync. Check the complete command, including
        // the projection, so the fake cannot hide a guard that returns a constant.
        var parameterTokens = cmd.Parameters.Select((p, i) => (Name: "@" + p.Name.TrimStart('@'), Token: $"@arg{i}"))
            .ToDictionary(p => p.Name, p => p.Token, StringComparer.Ordinal);
        var actual = NormalizeSql(Regex.Replace(cmd.CommandText, "@\\w+", match => parameterTokens.GetValueOrDefault(match.Value, match.Value)));
        var projection = Regex.Match(actual, @"^SELECT TOP\(2\) (\[[A-Za-z0-9_]+\])\.\[Value\] FROM \( (.*) \) AS (\[[A-Za-z0-9_]+\])$");
        Assert.That(projection.Success, Is.True, "Expected EF's scalar SingleAsync projection.");
        Assert.That(projection.Groups[1].Value, Is.EqualTo(projection.Groups[3].Value));
        Assert.That(projection.Groups[2].Value, Is.EqualTo(NormalizeSql(expected)), "Guard SQL differs from the reviewed contract.");
    }

    private static string NormalizeSql(string sql) =>
        string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static int EvaluateReceiptPredicate(ExecutedSqlCommand cmd, DropSchemaCatalog catalog)
    {
        AssertGuardQuery(cmd, """
            SELECT CASE WHEN (SELECT COUNT_BIG(*) FROM dbo.NameKeyReleaseReceipt) = 1
                AND (SELECT COUNT_BIG(*) FROM dbo.CatalogCodeDropReceipt) = 1
                AND EXISTS (
                    SELECT 1 FROM dbo.NameKeyReleaseReceipt e CROSS JOIN dbo.CatalogCodeDropReceipt d
                    WHERE e.ReleaseId = 1 AND d.ReleaseId = 1
                        AND CONVERT(varbinary(32), e.Contract) = @arg0
                        AND CONVERT(varbinary(32), d.Contract) = @arg1
                        AND e.TableHash = @arg2 AND d.TableHash = e.TableHash)
                THEN 1 ELSE 0 END AS [Value]
            """, [Encoding.ASCII.GetBytes(ExpectedContract), Encoding.ASCII.GetBytes(ExpectedDropContract), Convert.FromHexString(ExpectedTableHash)]);
        if (catalog.NameKeyReleaseReceipts is not { Count: 1 } enforceRows
            || catalog.CatalogCodeDropReceipts is not { Count: 1 } dropRows)
        {
            return 0;
        }

        Assert.That(cmd.Parameters, Has.Count.EqualTo(3), "Expected Contract, DropContract, and TableHash parameters.");
        var expectedEnforceContract = Encoding.ASCII.GetString((byte[])cmd.Parameters[0].Value!);
        var expectedDropContract = Encoding.ASCII.GetString((byte[])cmd.Parameters[1].Value!);
        var expectedTableHash = (byte[])cmd.Parameters[2].Value!;

        var enforceRow = enforceRows[0];
        var dropRow = dropRows[0];
        var valid = enforceRow.ReleaseId == 1
            && dropRow.ReleaseId == 1
            && enforceRow.Contract == expectedEnforceContract
            && dropRow.Contract == expectedDropContract
            && enforceRow.TableHash.SequenceEqual(expectedTableHash)
            && dropRow.TableHash.SequenceEqual(enforceRow.TableHash);

        return valid ? 1 : 0;
    }

    private sealed record ColumnRow(
        string TableName,
        string ColumnName,
        string SqlTypeName,
        int MaxLength,
        bool IsNullable,
        bool HasDefault,
        bool IsComputed);

    private sealed record IndexRow(
        string TableName,
        string IndexName,
        string KeyColumns,
        int IndexType,
        bool IsUnique,
        bool IsDisabled,
        bool HasFilter,
        bool IsHypothetical,
        bool IgnoreDupKey);

    private sealed record ReceiptRow(int ReleaseId, string Contract, byte[] TableHash);

    private sealed class DropSchemaCatalog(
        List<string> appliedMigrations,
        List<ColumnRow> columns,
        List<IndexRow> indexes,
        List<ReceiptRow>? nameKeyReleaseReceipts,
        List<ReceiptRow>? catalogCodeDropReceipts)
    {
        public List<string> AppliedMigrations { get; } = appliedMigrations;
        public bool HasPhiEvidenceTables { get; set; } = true;
        public List<ColumnRow> Columns { get; } = columns;
        public List<IndexRow> Indexes { get; } = indexes;
        public List<ReceiptRow>? NameKeyReleaseReceipts { get; set; } = nameKeyReleaseReceipts;
        public List<ReceiptRow>? CatalogCodeDropReceipts { get; set; } = catalogCodeDropReceipts;
    }
}
#endif
