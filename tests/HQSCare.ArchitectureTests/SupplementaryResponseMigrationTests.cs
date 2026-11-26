using HQSCare.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class SupplementaryResponseMigrationTests
{
    [Test]
    public void Migration_BackfillsLegacyOnly_RemovesDefaultAndRefusesDestructiveDown()
    {
        var migration = new AddSupplementaryResponseInformation();
        var operations = migration.UpOperations;
        Assert.That(operations, Has.Count.EqualTo(2));
        Assert.That(operations[0], Is.TypeOf<AddColumnOperation>());
        Assert.That(operations[1], Is.TypeOf<SqlOperation>());
        var column = (AddColumnOperation)operations[0];
        var sql = (SqlOperation)operations[1];

        Assert.Multiple(() =>
        {
            Assert.That(column.Table, Is.EqualTo("SupplementaryRequests"));
            Assert.That(column.Name, Is.EqualTo("ResponseInformation"));
            Assert.That(column.ColumnType, Is.EqualTo("nvarchar(500)"));
            Assert.That(column.MaxLength, Is.EqualTo(500));
            Assert.That(column.IsNullable, Is.False);
            Assert.That(column.DefaultValue, Is.EqualTo("N/A - Migrated Baseline"));
            Assert.That(sql.Sql, Does.Contain("sys.default_constraints").And.Contain("QUOTENAME(@constraintName)"));
            Assert.That(sql.Sql, Does.Contain("[dbo].[SupplementaryRequests]").And.Contain("N'ResponseInformation'"));
            Assert.That(() => migration.DownOperations, Throws.TypeOf<NotSupportedException>());
        });
    }
}
