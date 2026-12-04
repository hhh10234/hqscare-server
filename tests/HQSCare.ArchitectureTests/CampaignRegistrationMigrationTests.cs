using HQSCare.Api.Design;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class CampaignRegistrationMigrationTests
{
    [Test]
    public void LatestMigration_TargetModelMatchesSnapshotAfterBranchIntegration()
    {
        using var context = new ApplicationDbContextFactory().CreateDbContext([]);
        var migrations = context.GetService<IMigrationsAssembly>();
        var latest = migrations.Migrations.OrderBy(x => x.Key, StringComparer.Ordinal).Last();
        var migration = migrations.CreateMigration(latest.Value, context.Database.ProviderName!);
        Assert.That(migrations.ModelSnapshot, Is.Not.Null);
        var initializer = context.GetService<IModelRuntimeInitializer>();
        var snapshotModel = initializer.Initialize(migrations.ModelSnapshot!.Model, designTime: true);
        var targetModel = initializer.Initialize(migration.TargetModel, designTime: true);
        var differ = context.GetService<IMigrationsModelDiffer>();
        Assert.That(differ.HasDifferences(snapshotModel.GetRelationalModel(), targetModel.GetRelationalModel()), Is.False,
            "The latest migration must describe the same relational schema as the merged snapshot.");
    }

    [Test]
    public void Migration_BackfillsBeforeEnforcingCodeUniquenessAndNullability()
    {
        var operations = new AddInputCampaignRegistrationDetails().UpOperations.ToList();
        var addedCode = operations.OfType<AddColumnOperation>().Single(x => x.Name == nameof(InputCampaign.CampaignCode));
        var backfill = operations.FindIndex(x => x is SqlOperation sql && sql.Sql.Contains("UPPER(REPLACE(CONVERT(varchar(36), [Id])", StringComparison.Ordinal));
        var required = operations.FindIndex(x => x is AlterColumnOperation column && column.Name == nameof(InputCampaign.CampaignCode) && !column.IsNullable);
        var unique = operations.FindIndex(x => x is CreateIndexOperation index && index.Name == "UX_InputCampaigns_CampaignCode" && index.IsUnique);
        Assert.Multiple(() =>
        {
            Assert.That(addedCode.IsNullable, Is.True, "Existing rows are populated before NOT NULL is imposed.");
            Assert.That(backfill, Is.GreaterThanOrEqualTo(0));
            Assert.That(required, Is.GreaterThan(backfill));
            Assert.That(unique, Is.GreaterThan(required));
            Assert.That(operations.OfType<DropColumnOperation>(), Is.Empty);
            Assert.That(operations.OfType<DropTableOperation>(), Is.Empty);
            Assert.That(operations.OfType<AlterColumnOperation>().Select(x => x.Name), Is.EqualTo(new[] { nameof(InputCampaign.CampaignCode) }));
        });
    }

    [Test]
    public void Migration_UnknownHistoricalDatesAreNullableAndNotInvented()
    {
        var operations = new AddInputCampaignRegistrationDetails().UpOperations;
        var dates = operations.OfType<AddColumnOperation>().Where(x => x.Name is nameof(InputCampaign.RegistrationStartDate) or nameof(InputCampaign.ExpectedDeliveryDate)).ToArray();
        Assert.That(dates, Has.Length.EqualTo(2));
        Assert.That(dates.All(x => x.IsNullable && x.DefaultValue is null && x.DefaultValueSql is null), Is.True);
        Assert.That(operations.OfType<SqlOperation>().All(x => !x.Sql.Contains("CreatedAt", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void Model_DeclaresCodeUniquenessAndDatePeriodConstraint()
    {
        using var context = new ApplicationDbContextFactory().CreateDbContext([]);
        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(InputCampaign));
        Assert.That(entity, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(entity!.FindProperty(nameof(InputCampaign.CampaignCode))!.GetMaxLength(), Is.EqualTo(35));
            Assert.That(entity.FindProperty(nameof(InputCampaign.CampaignCode))!.IsNullable, Is.False);
            Assert.That(entity.GetIndexes().Any(x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual([nameof(InputCampaign.CampaignCode)])), Is.True);
            Assert.That(entity.GetCheckConstraints().Any(x => x.Name == "CK_InputCampaigns_RegistrationPeriod"), Is.True);
        });
    }
}
