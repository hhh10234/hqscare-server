using System.Reflection;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public sealed class AuditIpMigrationIntegrationTests
{
    private static readonly string[] _expectedColumns = ["ChangedAt", "Id"];

    [Test]
    public void Migration_AddChangeHistoryClientIp_Up_ConfiguresNullableColumnAndFilteredIndex()
    {
        var migrationType = typeof(AddChangeHistoryClientIp);
        Assert.That(migrationType, Is.Not.Null);

        var instance = (Migration)Activator.CreateInstance(migrationType)!;
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");

        var upMethod = migrationType.GetMethod("Up", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(upMethod, Is.Not.Null);
        upMethod!.Invoke(instance, [builder]);

        var addColumn = builder.Operations.OfType<AddColumnOperation>()
            .SingleOrDefault(c => c.Table == "ChangeHistories" && c.Name == "ClientIp");
        Assert.That(addColumn, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(addColumn!.ClrType, Is.EqualTo(typeof(string)));
            Assert.That(addColumn.ColumnType, Is.EqualTo("varchar(45)"));
            Assert.That(addColumn.MaxLength, Is.EqualTo(45));
            Assert.That(addColumn.IsUnicode, Is.False);
            Assert.That(addColumn.IsNullable, Is.True);
        });

        var createIndex = builder.Operations.OfType<CreateIndexOperation>()
            .SingleOrDefault(i => i.Table == "ChangeHistories" && i.Name == "IX_ChangeHistories_ChangedAt_Id");
        Assert.That(createIndex, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(createIndex!.Columns, Is.EqualTo(_expectedColumns));
            Assert.That(createIndex.Filter, Is.EqualTo("[ClientIp] IS NOT NULL"));
        });
    }

    [Test]
    public void Migration_AddChangeHistoryClientIp_Down_RefusesDowngrade()
    {
        var migrationType = typeof(AddChangeHistoryClientIp);
        var instance = (Migration)Activator.CreateInstance(migrationType)!;
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");

        var downMethod = migrationType.GetMethod("Down", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(downMethod, Is.Not.Null);

        var ex = Assert.Throws<TargetInvocationException>(() => downMethod!.Invoke(instance, [builder]));
        Assert.That(ex!.InnerException, Is.InstanceOf<NotSupportedException>());
        Assert.That(ex.InnerException!.Message, Does.Contain("Downgrade is not supported"));
    }

    [Test]
    public void ModelSnapshot_ContainsClientIpAndFilteredIndex()
    {
        var snapshotType = typeof(ApplicationDbContextModelSnapshot);
        Assert.That(snapshotType, Is.Not.Null);

        var snapshot = (ModelSnapshot)Activator.CreateInstance(snapshotType)!;
        var model = snapshot.Model;
        var entity = model.FindEntityType("HQSCare.Domain.Entities.ChangeHistory");
        Assert.That(entity, Is.Not.Null);

        var property = entity!.FindProperty("ClientIp");
        Assert.That(property, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(property!.GetMaxLength(), Is.EqualTo(45));
            Assert.That(property.IsUnicode(), Is.False);
            Assert.That(property.IsNullable, Is.True);
            Assert.That(property.GetColumnType(), Is.EqualTo("varchar(45)"));
        });

        var index = entity.GetIndexes()
            .SingleOrDefault(i => i.GetDatabaseName() == "IX_ChangeHistories_ChangedAt_Id");
        Assert.That(index, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(index!.Properties.Select(p => p.Name), Is.EqualTo(_expectedColumns));
            Assert.That(index.GetFilter(), Is.EqualTo("[ClientIp] IS NOT NULL"));
        });
    }

    [Test]
    public void ModelSnapshot_LegacyChangeHistoryMetadata_PreservesExistingSchemaProperties()
    {
        var snapshot = new ApplicationDbContextModelSnapshot();
        var entity = snapshot.Model.FindEntityType("HQSCare.Domain.Entities.ChangeHistory");
        Assert.That(entity, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(entity!.FindProperty("Id")!.IsNullable, Is.False);
            Assert.That(entity.FindProperty("EntityType")!.GetMaxLength(), Is.EqualTo(ChangeHistory.MaxEntityTypeLength));
            Assert.That(entity.FindProperty("Action")!.GetMaxLength(), Is.EqualTo(ChangeHistory.MaxActionLength));
            Assert.That(entity.FindProperty("ChangedAt")!.IsNullable, Is.False);
            Assert.That(entity.FindProperty("ActorType")!.GetMaxLength(), Is.EqualTo(20));
        });
    }
}
