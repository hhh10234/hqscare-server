using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Common;

[TestFixture]
public class BaseEntityTests
{
    private sealed class TestEntity(Guid id) : BaseEntity(id)
    {
        public void AddTestEvent(IDomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    private sealed record TestDomainEvent(DateTimeOffset OccurredOn) : IDomainEvent;

    [Test]
    public void Entities_With_Same_Id_Should_Be_Equal()
    {
        var id = Guid.NewGuid();
        var entity1 = new TestEntity(id);
        var entity2 = new TestEntity(id);

        Assert.That(entity1.Equals(entity2), Is.True);
    }

    [Test]
    public void Entities_With_Different_Id_Should_Not_Be_Equal()
    {
        var entity1 = new TestEntity(Guid.NewGuid());
        var entity2 = new TestEntity(Guid.NewGuid());

        Assert.That(entity1.Equals(entity2), Is.False);
    }

    [Test]
    public void DomainEvents_Should_Be_Added_And_Cleared()
    {
        var entity = new TestEntity(Guid.NewGuid());
        var domainEvent = new TestDomainEvent(DateTimeOffset.UtcNow);

        entity.AddTestEvent(domainEvent);

        Assert.That(entity.DomainEvents, Has.Count.EqualTo(1));

        entity.ClearDomainEvents();

        Assert.That(entity.DomainEvents, Is.Empty);
    }
}
