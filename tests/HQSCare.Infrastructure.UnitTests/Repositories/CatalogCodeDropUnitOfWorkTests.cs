#if NAME_KEY_DROP
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class CatalogCodeDropUnitOfWorkTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
    private static readonly string[] LegacyCodeTokens = ["OrchardCode", "ZoneCode", "RowCode", "[Code]"];

    [TestCaseSource(nameof(V1ConflictCases))]
    public async Task SaveChangesAsync_WhenV1NameIndexConflicts_ReturnsTypedErrorWithoutLegacyCodeOrCommittedAudit(
        V1ConflictCase testCase)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => HandleSaveAndLookup(
                cmd,
                testCase.SqlNumber,
                testCase.TableObjectName,
                testCase.IndexName,
                testCase.WinnerNameFromDb));

        await using var context = CreateContext(connection);
        var uow = new UnitOfWork(context);

        ISpatialTransactionScope? spatialScope = null;
        if (testCase.RequiresSpatialTransaction)
        {
            var spatialTxManager = new SpatialTransactionManager(context);
            spatialScope = await spatialTxManager.BeginSpatialTransactionAsync(Guid.NewGuid(), ct);
            Assert.That(spatialScope.IsAcquired, Is.True);
        }

        try
        {
            var entityId = StageCatalogEntity(context, testCase.Scope);
            var stagedAudit = ChangeHistory.Create(
                testCase.Scope,
                entityId,
                "CREATE",
                "Name",
                null,
                "{\"Name\":\"Candidate\"}",
                null,
                Guid.NewGuid(),
                ActorType.User,
                FixedUtcNow);
            await context.ChangeHistories.AddAsync(stagedAudit, ct);

            var result = await uow.SaveChangesAsync(ct);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsFailure, Is.True);
                Assert.That(result.Error, Is.EqualTo(testCase.ExpectedError));
                Assert.That(connection.CommittedTransactionCount, Is.EqualTo(0), "No transaction may commit on conflict.");
                if (testCase.RequiresSpatialTransaction)
                {
                    Assert.That(connection.RolledBackTransactionCount, Is.EqualTo(1), "Spatial transaction must roll back on conflict.");
                }

                Assert.That(context.Entry(stagedAudit).State, Is.EqualTo(EntityState.Added),
                    "Staged ChangeHistory must not be accepted as committed.");
                Assert.That(connection.Commands.Any(c => c.CommandText.Contains("INSERT INTO [ChangeHistories]", StringComparison.Ordinal)
                    && c.CommandText.Contains("COMMIT", StringComparison.Ordinal)), Is.False);
                Assert.That(connection.Commands.Any(c => ContainsLegacyCodeToken(c.CommandText)), Is.False,
                    "Drop UnitOfWork must never read or write legacy code columns.");
            });
        }
        finally
        {
            if (spatialScope is not null)
            {
                await spatialScope.DisposeAsync();
            }
        }
    }

    [TestCase("MemberOrchard", "dbo.MemberOrchards", "UX_MemberOrchards_NormalizedNameKey", "MemberOrchard.NameAlreadyExists")]
    [TestCase("Zone", "dbo.Zones", "UX_Zones_MemberOrchardId_NormalizedNameKey", "Zone.NameAlreadyExists")]
    [TestCase("PlantingRow", "dbo.PlantingRows", "UX_PlantingRows_ZoneId_NormalizedNameKey", "PlantingRow.NameAlreadyExists")]
    [TestCase("FruitType", "dbo.FruitTypes", "UX_FruitTypes_NormalizedNameKey", "FruitType.NameAlreadyExists")]
    [TestCase("Variety", "dbo.Varieties", "UX_Varieties_FruitTypeId_NormalizedNameKey", "Variety.NameAlreadyExists")]
    public async Task SaveChangesAsync_WhenModifiedCatalogConflictsOnV1Index_ReturnsTypedNameAlreadyExists(
        string scope, string tableObjectName, string indexName, string expectedErrorCode)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => HandleSaveAndLookup(
                cmd,
                sqlNumber: 2601,
                tableObjectName,
                indexName,
                winnerNameFromDb: "Existing Winner",
                throwOnUpdateOnly: true));

        await using var context = CreateContext(connection);
        var uow = new UnitOfWork(context);

        var entity = AddCatalogEntity(context, scope, "Initial Name");
        var seedResult = await uow.SaveChangesAsync(ct);
        Assert.That(seedResult.IsSuccess, Is.True);

        RenameCatalogEntity(entity, "Renamed Candidate");
        var result = await uow.SaveChangesAsync(ct);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(expectedErrorCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(connection.Commands.Any(c => ContainsLegacyCodeToken(c.CommandText)), Is.False);
        });
    }

    [TestCase("FruitType", "dbo.FruitTypes", "UX_FruitTypes_NormalizedNameKey", "Candidate Fruit")]
    [TestCase("Variety", "dbo.Varieties", "UX_Varieties_FruitTypeId_NormalizedNameKey", "Candidate Variety")]
    public async Task SaveChangesAsync_WhenCatalogWinnerLookupReturnsEmpty_FallsBackToCandidateNameWithoutLegacyCode(
        string scope, string tableObjectName, string indexName, string candidateName)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => HandleSaveAndLookup(
                cmd,
                sqlNumber: 2627,
                tableObjectName,
                indexName,
                winnerNameFromDb: null));

        await using var context = CreateContext(connection);
        var uow = new UnitOfWork(context);

        StageCatalogEntity(context, scope, candidateName);
        var result = await uow.SaveChangesAsync(ct);

        var expected = scope == "FruitType"
            ? FruitTypeErrors.NameAlreadyExists(candidateName)
            : VarietyErrors.NameAlreadyExists(candidateName);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(expected));
            Assert.That(connection.Commands.Any(c => c.CommandText.Contains("NormalizedNameKey", StringComparison.Ordinal)), Is.True,
                "Expected winner lookup to filter by NormalizedNameKey.");
            Assert.That(connection.Commands.Any(c => ContainsLegacyCodeToken(c.CommandText)), Is.False);
        });
    }

    [TestCaseSource(nameof(UnrelatedUniqueCases))]
    public async Task SaveChangesAsync_WhenUnrelatedOrLegacyIndexViolated_DoesNotMisclassifyAsCatalogNameAlreadyExists(
        UnrelatedConflictCase testCase)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => HandleSaveAndLookup(
                cmd,
                testCase.SqlNumber,
                testCase.TableObjectName,
                testCase.IndexName,
                testCase.LookupValue));

        await using var context = CreateContext(connection);
        var uow = new UnitOfWork(context);

        StageNonV1OrControlEntity(context, testCase.EntityKind);
        var result = await uow.SaveChangesAsync(ct);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(testCase.ExpectedError));
            Assert.That(result.Error.Code, Does.Not.EndWith(".NameAlreadyExists").Or.EqualTo("InputProduct.NameAlreadyExists"));
            Assert.That(result.Error.Code, Does.Not.Contain("FruitType.CodeAlreadyExists"));
            Assert.That(result.Error.Code, Does.Not.Contain("Variety.CodeAlreadyExists"));
            Assert.That(result.Error.Code, Does.Not.Contain("MemberOrchard.CodeAlreadyExists"));
            Assert.That(result.Error.Code, Does.Not.Contain("Zone.ZoneCodeAlreadyExists"));
            Assert.That(result.Error.Code, Does.Not.Contain("PlantingRow.RowCodeAlreadyExists"));
        });
    }

    public static IEnumerable<V1ConflictCase> V1ConflictCases()
    {
        foreach (var sqlNumber in new[] { 2601, 2627 })
        {
            yield return new("MemberOrchard", sqlNumber, "dbo.MemberOrchards", "UX_MemberOrchards_NormalizedNameKey",
                MemberOrchardErrors.NameAlreadyExists, RequiresSpatialTransaction: false, WinnerNameFromDb: null);
            yield return new("Zone", sqlNumber, "dbo.Zones", "UX_Zones_MemberOrchardId_NormalizedNameKey",
                ZoneErrors.NameAlreadyExists, RequiresSpatialTransaction: true, WinnerNameFromDb: null);
            yield return new("PlantingRow", sqlNumber, "dbo.PlantingRows", "UX_PlantingRows_ZoneId_NormalizedNameKey",
                PlantingRowErrors.NameAlreadyExists, RequiresSpatialTransaction: true, WinnerNameFromDb: null);
            yield return new("FruitType", sqlNumber, "dbo.FruitTypes", "UX_FruitTypes_NormalizedNameKey",
                FruitTypeErrors.NameAlreadyExists("Winner Fruit"), RequiresSpatialTransaction: false, WinnerNameFromDb: "Winner Fruit");
            yield return new("Variety", sqlNumber, "dbo.Varieties", "UX_Varieties_FruitTypeId_NormalizedNameKey",
                VarietyErrors.NameAlreadyExists("Winner Variety"), RequiresSpatialTransaction: false, WinnerNameFromDb: "Winner Variety");
        }
    }

    public static IEnumerable<UnrelatedConflictCase> UnrelatedUniqueCases()
    {
        yield return new("Unit", 2601, "dbo.Units", "IX_Units_Code", "Kilogram", UnitErrors.CodeAlreadyExists("UNIT_01", "Kilogram"));
        yield return new("InputProduct", 2627, "dbo.InputProducts", "UQ_InputProducts_Name_Manufacturer", null,
            CommonErrors.UniqueConstraintViolation);
        yield return new("InventoryItem", 2601, "dbo.InventoryItems", "UQ_InventoryItem_Orchard_Product", null,
            InventoryItemErrors.ProductAlreadyMapped);
        yield return new("OutputContract", 2627, "dbo.OutputContracts", "UX_OutputContracts_ContractCode", null,
            OutputContractErrors.CodeAlreadyExists);
        yield return new("User", 2601, "dbo.Users", "IX_Users_Email", null, CommonErrors.UniqueConstraintViolation);

        // Legacy code indexes and non-unique FruitTypes.Name must NOT map to legacy code errors or catalog NameAlreadyExists on Drop.
        yield return new("MemberOrchard", 2601, "dbo.MemberOrchards", "IX_MemberOrchards_OrchardCode", null,
            CommonErrors.UniqueConstraintViolation);
        yield return new("Zone", 2601, "dbo.Zones", "IX_Zones_MemberOrchardId_ZoneCode", null,
            CommonErrors.UniqueConstraintViolation);
        yield return new("PlantingRow", 2601, "dbo.PlantingRows", "IX_PlantingRows_ZoneId_RowCode", null,
            CommonErrors.UniqueConstraintViolation);
        yield return new("FruitType", 2601, "dbo.FruitTypes", "IX_FruitTypes_Code", null,
            CommonErrors.UniqueConstraintViolation);
        yield return new("FruitType", 2601, "dbo.FruitTypes", "IX_FruitTypes_Name", "Winner Fruit",
            CommonErrors.UniqueConstraintViolation);
        yield return new("Variety", 2601, "dbo.Varieties", "UQ_Varieties_FruitType_Code", null,
            CommonErrors.UniqueConstraintViolation);
        yield return new("MemberOrchard", 2627, "dbo.MemberOrchards", "IX_Unrelated_Constraint", null,
            CommonErrors.UniqueConstraintViolation);
    }

    private static ApplicationDbContext CreateContext(OfflineSqlConnection connection) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection, sql => sql.UseNetTopologySuite())
            .Options);

    private static OfflineSqlDataReader HandleSaveAndLookup(
        ExecutedSqlCommand cmd,
        int sqlNumber,
        string tableObjectName,
        string indexName,
        string? winnerNameFromDb,
        bool throwOnUpdateOnly = false)
    {
        if (cmd.CommandText.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase))
        {
            if (throwOnUpdateOnly)
            {
                if (cmd.CommandText.Contains("INSERTED.[IsDeleted]", StringComparison.Ordinal))
                {
                    return new OfflineSqlDataReader(
                        ["IsDeleted", "RowVersion"],
                        [typeof(bool), typeof(byte[])],
                        [[false, (byte[])[1, 0, 0, 0, 0, 0, 0, 1]]]);
                }

                return OfflineSqlDataReader.SingleRowVersion();
            }

            throw SqlExceptionTestFactory.CreateUniqueViolation(sqlNumber, tableObjectName, indexName);
        }

        if (cmd.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase))
        {
            throw SqlExceptionTestFactory.CreateUniqueViolation(sqlNumber, tableObjectName, indexName);
        }

        if (cmd.CommandText.Contains("FROM [FruitTypes]", StringComparison.Ordinal)
            || cmd.CommandText.Contains("FROM [Varieties]", StringComparison.Ordinal)
            || cmd.CommandText.Contains("FROM [Units]", StringComparison.Ordinal))
        {
            return OfflineSqlDataReader.SingleStringOrEmpty("Name", winnerNameFromDb);
        }

        return OfflineSqlDataReader.Empty();
    }

    private static BaseEntity AddCatalogEntity(
        ApplicationDbContext context,
        string scope,
        string name)
    {
        BaseEntity entity = scope switch
        {
            "MemberOrchard" => MemberOrchard.Create(name, "Test address"),
            "Zone" => Zone.Create(Guid.NewGuid(), name, CreatePolygon()),
            "PlantingRow" => PlantingRow.Create(Guid.NewGuid(), name, CreateLineString()),
            "FruitType" => FruitType.Create(name),
            "Variety" => Variety.Create(Guid.NewGuid(), name),
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null),
        };

        context.Add(entity);
        return entity;
    }

    private static void RenameCatalogEntity(BaseEntity entity, string newName)
    {
        switch (entity)
        {
            case MemberOrchard orchard:
                orchard.UpdateDetails(newName, orchard.Address, orchard.ApproximateArea, orchard.ContactInformation);
                break;
            case Zone zone:
                zone.UpdateDetails(newName);
                break;
            case PlantingRow row:
                row.UpdateDetails(newName);
                break;
            case FruitType fruitType:
                fruitType.Update(newName, fruitType.Description);
                break;
            case Variety variety:
                variety.Update(newName, variety.Description);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(entity), entity.GetType().Name, null);
        }
    }

    private static Guid StageCatalogEntity(
        ApplicationDbContext context,
        string scope,
        string name = "Candidate Name") =>
        AddCatalogEntity(context, scope, name).Id;

    private static void StageNonV1OrControlEntity(ApplicationDbContext context, string entityKind)
    {
        switch (entityKind)
        {
            case "Unit":
                context.Units.Add(Unit.Create("UNIT_01", "Kilogram"));
                break;
            case "InputProduct":
                context.InputProducts.Add(InputProduct.Create("NPK 16-16-8", "Fertilizer", "Bag 50kg", manufacturer: "Maker B"));
                break;
            case "InventoryItem":
                context.InventoryItems.Add(InventoryItem.CreateConsumableMaterial(
                    Guid.NewGuid(), "Item A", Guid.NewGuid(), 1.0m, Guid.NewGuid()).Value);
                break;
            case "OutputContract":
                context.OutputContracts.Add(OutputContract.Create(
                    "CTR-2026-001", "Buyer A", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)).Value);
                break;
            case "User":
                context.Users.Add(User.Create("owner_01", "owner@hqscare.test", "hash", "Owner One"));
                break;
            case "MemberOrchard":
            case "Zone":
            case "PlantingRow":
            case "FruitType":
            case "Variety":
                StageCatalogEntity(context, entityKind);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(entityKind), entityKind, null);
        }
    }

    private static Polygon CreatePolygon() => GeometryFactory.CreatePolygon([
        new Coordinate(105.70, 10.00), new Coordinate(105.80, 10.00), new Coordinate(105.80, 10.10),
        new Coordinate(105.70, 10.10), new Coordinate(105.70, 10.00)]);

    private static LineString CreateLineString() => GeometryFactory.CreateLineString([
        new Coordinate(105.72, 10.02), new Coordinate(105.74, 10.04)]);

    private static bool ContainsLegacyCodeToken(string sql) =>
        LegacyCodeTokens.Any(token => sql.Contains(token, StringComparison.OrdinalIgnoreCase));

    public sealed record V1ConflictCase(
        string Scope,
        int SqlNumber,
        string TableObjectName,
        string IndexName,
        Error ExpectedError,
        bool RequiresSpatialTransaction,
        string? WinnerNameFromDb);

    public sealed record UnrelatedConflictCase(
        string EntityKind,
        int SqlNumber,
        string TableObjectName,
        string IndexName,
        string? LookupValue,
        Error ExpectedError);
}
#endif
