using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class SecurityOperationModelMetadataTests
{
    private static readonly string[] _primaryKey = ["Id"];
    private static readonly string[] _revocationScan = ["RevocationState", "CreatedAt", "Id"];
    private static readonly string[] _unlockScan = ["UnlockState", "CreatedAt", "Id"];
    private static readonly string[] _eventIdentity = ["OperationId", "Step", "State"];
    private static readonly string[] _eventConstraints = ["CK_SecurityOperationEvents_Step", "CK_SecurityOperationEvents_State"];
    private static readonly string[] _eventProperties = ["Id", "OperationId", "Step", "State", "OccurredAt"];
    private static readonly string[] _historyCorrelation = ["SecurityOperationId", "SecurityOperationStep"];
    private static readonly string[] _g6Relationships =
    [
        "SecurityOperation.ActorId->User.Id:True",
        "SecurityOperation.TargetUserId->User.Id:True",
        "SecurityOperationEvent.OperationId->SecurityOperation.Id:True",
        "ChangeHistory.SecurityOperationId->SecurityOperation.Id:False"
    ];

    private ApplicationDbContext _context = null!;
    private IModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(options => options.UseNetTopologySuite()).Options);
        _model = _context.GetService<IDesignTimeModel>().Model;
    }

    [TearDown]
    public void TearDown() => _context.Dispose();

    [Test]
    public void G6Relationships_DeclareExactFourIndexedNonCascadingForeignKeys()
    {
        var relationships = _model.GetEntityTypes().SelectMany(e => e.GetForeignKeys())
            .Where(fk => fk.DeclaringEntityType.ClrType == typeof(SecurityOperation)
                || fk.DeclaringEntityType.ClrType == typeof(SecurityOperationEvent)
                || fk.PrincipalEntityType.ClrType == typeof(SecurityOperation)
                || fk.PrincipalEntityType.ClrType == typeof(SecurityOperationEvent))
            .ToList();
        Assert.Multiple(() =>
        {
            Assert.That(relationships, Has.Count.EqualTo(4));
            Assert.That(relationships.Select(fk =>
                $"{fk.DeclaringEntityType.ClrType.Name}.{string.Join(',', fk.Properties.Select(p => p.Name))}"
                + $"->{fk.PrincipalEntityType.ClrType.Name}.{string.Join(',', fk.PrincipalKey.Properties.Select(p => p.Name))}:{fk.IsRequired}"),
                Is.EquivalentTo(_g6Relationships));
            foreach (var relationship in relationships)
            {
                Assert.That(SecurityOperationForeignKeyScope.IsG6Relationship(relationship), Is.True);
                Assert.That(relationship.DeleteBehavior, Is.EqualTo(DeleteBehavior.NoAction));
                Assert.That(relationship.DeclaringEntityType.GetIndexes().Any(i =>
                    i.Properties.Take(relationship.Properties.Count).SequenceEqual(relationship.Properties)), Is.True);
            }

            var baselineChanger = _model.FindEntityType(typeof(ChangeHistory))!.GetForeignKeys()
                .Single(fk => fk.Properties.Any(p => p.Name == nameof(ChangeHistory.ChangedBy)));
            Assert.That(SecurityOperationForeignKeyScope.IsG6Relationship(baselineChanger), Is.False);
        });
    }

    [Test]
    public void OperationModel_IdempotencyClaimAndPendingScanAreDatabaseBacked()
    {
        var entity = _model.FindEntityType(typeof(SecurityOperation))!;
        Assert.Multiple(() =>
        {
            Assert.That(entity.GetTableName(), Is.EqualTo("SecurityOperations"));
            Assert.That(entity.FindPrimaryKey()!.Properties.Select(p => p.Name), Is.EqualTo(_primaryKey));
            Assert.That(entity.FindProperty("Id")!.ValueGenerated, Is.EqualTo(ValueGenerated.Never));
            Assert.That(entity.FindProperty("RowVersion")!.IsConcurrencyToken, Is.True);
            Assert.That(entity.FindProperty("RowVersion")!.ValueGenerated, Is.EqualTo(ValueGenerated.OnAddOrUpdate));
            Assert.That(entity.FindProperty("Fingerprint")!.GetMaxLength(), Is.EqualTo(64));
            Assert.That(entity.FindProperty("Reason")!.IsUnicode(), Is.Not.False);
            Assert.That(entity.GetIndexes().Any(i => i.Properties.Select(p => p.Name)
                .SequenceEqual(_revocationScan)), Is.True);
            Assert.That(entity.GetIndexes().Any(i => i.Properties.Select(p => p.Name)
                .SequenceEqual(_unlockScan)), Is.True);
            Assert.That(entity.GetForeignKeys().All(f => f.DeleteBehavior == DeleteBehavior.NoAction), Is.True);
        });
    }

    [Test]
    public void HistoryModel_CorrelationIsOptionalPairedAndUnique()
    {
        var entity = _model.FindEntityType(typeof(ChangeHistory))!;
        var index = entity.GetIndexes().Single(i => i.Properties.Select(p => p.Name).SequenceEqual(_historyCorrelation));
        var foreignKey = entity.GetForeignKeys().Single(f => f.Properties.Any(p => p.Name == "SecurityOperationId"));
        Assert.Multiple(() =>
        {
            Assert.That(entity.FindProperty("SecurityOperationId")!.IsNullable, Is.True);
            Assert.That(entity.FindProperty("SecurityOperationStep")!.IsNullable, Is.True);
            Assert.That(index.IsUnique, Is.True);
            Assert.That(index.GetFilter(), Is.EqualTo("[SecurityOperationId] IS NOT NULL AND [SecurityOperationStep] IS NOT NULL"));
            Assert.That(foreignKey.DeleteBehavior, Is.EqualTo(DeleteBehavior.NoAction));
            Assert.That(foreignKey.PrincipalEntityType.ClrType, Is.EqualTo(typeof(SecurityOperation)));
            Assert.That(entity.GetCheckConstraints().Any(c => c.Name == "CK_ChangeHistories_SecurityOperationCorrelation"), Is.True);
        });
    }

    [Test]
    public void EventModel_CorrelatedEventsCannotDuplicateOrCascadeDelete()
    {
        var entity = _model.FindEntityType(typeof(SecurityOperationEvent))!;
        Assert.Multiple(() =>
        {
            Assert.That(entity.GetTableName(), Is.EqualTo("SecurityOperationEvents"));
            Assert.That(entity.GetIndexes().Any(i => i.IsUnique && i.Properties.Select(p => p.Name)
                .SequenceEqual(_eventIdentity)), Is.True);
            Assert.That(entity.GetForeignKeys().Single().DeleteBehavior, Is.EqualTo(DeleteBehavior.NoAction));
            Assert.That(entity.GetCheckConstraints().Select(c => c.Name), Is.EquivalentTo(_eventConstraints));
            Assert.That(entity.GetProperties().Select(p => p.Name), Is.EquivalentTo(_eventProperties));
        });
    }
}
