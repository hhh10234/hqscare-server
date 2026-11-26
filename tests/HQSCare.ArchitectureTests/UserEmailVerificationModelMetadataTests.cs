using System.Reflection;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class UserEmailVerificationModelMetadataTests
{
    private const string MigrationSuffix = "_AddUserEmailVerifiedAt";

    [Test]
    public void UserEmailVerifiedAt_IsNullableDateTimeOffsetColumn()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;
        using var context = new ApplicationDbContext(options);
        var property = context.GetService<IDesignTimeModel>().Model
            .FindEntityType(typeof(User))!
            .FindProperty(nameof(User.EmailVerifiedAt));

        Assert.That(property, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(property!.ClrType, Is.EqualTo(typeof(DateTimeOffset?)));
            Assert.That(property.IsNullable, Is.True);
        });
    }

    [Test]
    public void AddUserEmailVerifiedAtMigration_OnlyAddsNullableColumnWithoutDataChanges()
    {
        var migrationTypes = typeof(ApplicationDbContext).Assembly.GetTypes()
            .Where(t => typeof(Migration).IsAssignableFrom(t) &&
                t.GetCustomAttribute<MigrationAttribute>()?.Id.EndsWith(MigrationSuffix, StringComparison.Ordinal) == true)
            .ToList();

        Assert.That(migrationTypes, Has.Count.EqualTo(1));
        var migration = (Migration)Activator.CreateInstance(migrationTypes[0])!;
        var operations = migration.UpOperations;

        Assert.That(operations, Has.Count.EqualTo(1));
        var add = operations[0] as AddColumnOperation;
        Assert.That(add, Is.Not.Null, "The migration must not run SQL or update existing rows.");
        Assert.Multiple(() =>
        {
            Assert.That(add!.Table, Is.EqualTo("Users"));
            Assert.That(add.Name, Is.EqualTo(nameof(User.EmailVerifiedAt)));
            Assert.That(add.ClrType, Is.EqualTo(typeof(DateTimeOffset)));
            Assert.That(add.IsNullable, Is.True);
            Assert.That(add.DefaultValue, Is.Null);
            Assert.That(add.DefaultValueSql, Is.Null);
        });
    }
}
