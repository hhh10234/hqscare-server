using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class ChangeHistoryTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 7, 6, 30, 0, TimeSpan.Zero);

    [Test]
    public void Create_WithValidParameters_SetsAllPropertiesAndTrimsStrings()
    {
        var entityId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var history = ChangeHistory.Create(
            "  Plant  ",
            entityId,
            "  Update  ",
            "VarietyId,PlantingDate",
            "{\"varietyId\":\"11111111-1111-1111-1111-111111111111\"}",
            "{\"varietyId\":\"22222222-2222-2222-2222-222222222222\"}",
            "  Correction of variety  ",
            userId,
            ActorType.User,
            _now,
            "192.0.2.1");

        Assert.Multiple(() =>
        {
            Assert.That(history.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(history.EntityType, Is.EqualTo("Plant"));
            Assert.That(history.EntityId, Is.EqualTo(entityId));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("VarietyId,PlantingDate"));
            Assert.That(history.OldValues, Is.EqualTo("{\"varietyId\":\"11111111-1111-1111-1111-111111111111\"}"));
            Assert.That(history.NewValues, Is.EqualTo("{\"varietyId\":\"22222222-2222-2222-2222-222222222222\"}"));
            Assert.That(history.Reason, Is.EqualTo("Correction of variety"));
            Assert.That(history.ChangedBy, Is.EqualTo(userId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_now));
            Assert.That(history.ClientIp, Is.EqualTo("192.0.2.1"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_WithNullOrWhitespaceReason_SetsReasonToNull(string? reason)
    {
        var history = ChangeHistory.Create(
            "Plant",
            Guid.NewGuid(),
            "Update",
            null,
            null,
            null,
            reason,
            Guid.NewGuid(),
            ActorType.User,
            _now);

        Assert.That(history.Reason, Is.Null);
    }

    [Test]
    public void Create_WithIpv6ClientIp_SetsClientIp()
    {
        var history = ChangeHistory.Create(
            "Plant",
            Guid.NewGuid(),
            "Update",
            null,
            null,
            null,
            null,
            Guid.NewGuid(),
            ActorType.User,
            _now,
            "2001:db8::1");

        Assert.That(history.ClientIp, Is.EqualTo("2001:db8::1"));
    }

    [Test]
    public void Create_WithoutClientIp_DefaultsToNull()
    {
        var history = ChangeHistory.Create(
            "Plant",
            Guid.NewGuid(),
            "Update",
            null,
            null,
            null,
            null,
            Guid.NewGuid(),
            ActorType.User,
            _now);

        Assert.That(history.ClientIp, Is.Null);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_WithNullOrWhitespaceEntityType_ThrowsArgumentException(string? entityType)
    {
        Assert.That(
            () => ChangeHistory.Create(
                entityType!,
                Guid.NewGuid(),
                "Update",
                null,
                null,
                null,
                null,
                Guid.NewGuid(),
                ActorType.User,
                _now),
            Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Create_WithEntityTypeExceedingMaxLength_ThrowsArgumentException()
    {
        var tooLong = new string('E', ChangeHistory.MaxEntityTypeLength + 1);
        Assert.That(
            () => ChangeHistory.Create(
                tooLong,
                Guid.NewGuid(),
                "Update",
                null,
                null,
                null,
                null,
                Guid.NewGuid(),
                ActorType.User,
                _now),
            Throws.ArgumentException.With.Message.Contains("Entity type cannot exceed"));

        var exactMax = new string('E', ChangeHistory.MaxEntityTypeLength);
        var history = ChangeHistory.Create(
            exactMax,
            Guid.NewGuid(),
            "Update",
            null,
            null,
            null,
            null,
            Guid.NewGuid(),
            ActorType.User,
            _now);
        Assert.That(history.EntityType, Is.EqualTo(exactMax));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_WithNullOrWhitespaceAction_ThrowsArgumentException(string? action)
    {
        Assert.That(
            () => ChangeHistory.Create(
                "Plant",
                Guid.NewGuid(),
                action!,
                null,
                null,
                null,
                null,
                Guid.NewGuid(),
                ActorType.User,
                _now),
            Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Create_WithActionExceedingMaxLength_ThrowsArgumentException()
    {
        var tooLong = new string('A', ChangeHistory.MaxActionLength + 1);
        Assert.That(
            () => ChangeHistory.Create(
                "Plant",
                Guid.NewGuid(),
                tooLong,
                null,
                null,
                null,
                null,
                Guid.NewGuid(),
                ActorType.User,
                _now),
            Throws.ArgumentException.With.Message.Contains("Action cannot exceed"));

        var exactMax = new string('A', ChangeHistory.MaxActionLength);
        var history = ChangeHistory.Create(
            "Plant",
            Guid.NewGuid(),
            exactMax,
            null,
            null,
            null,
            null,
            Guid.NewGuid(),
            ActorType.User,
            _now);
        Assert.That(history.Action, Is.EqualTo(exactMax));
    }

    [Test]
    public void Create_WithEmptyEntityId_ThrowsArgumentException()
    {
        Assert.That(
            () => ChangeHistory.Create(
                "Plant",
                Guid.Empty,
                "Update",
                null,
                null,
                null,
                null,
                Guid.NewGuid(),
                ActorType.User,
                _now),
            Throws.ArgumentException.With.Message.Contains("Entity identifier cannot be empty Guid"));
    }

    [Test]
    public void Create_WithReasonExceedingMaxLength_ThrowsArgumentException()
    {
        var tooLong = new string('R', ChangeHistory.MaxReasonLength + 1);
        Assert.That(
            () => ChangeHistory.Create(
                "Plant",
                Guid.NewGuid(),
                "Update",
                null,
                null,
                null,
                tooLong,
                Guid.NewGuid(),
                ActorType.User,
                _now),
            Throws.ArgumentException.With.Message.Contains("Reason cannot exceed"));

        var exactMax = new string('R', ChangeHistory.MaxReasonLength);
        var history = ChangeHistory.Create(
            "Plant",
            Guid.NewGuid(),
            "Update",
            null,
            null,
            null,
            exactMax,
            Guid.NewGuid(),
            ActorType.User,
            _now);
        Assert.That(history.Reason, Is.EqualTo(exactMax));
    }

    [Test]
    public void Create_WithEmptyChangedBy_ThrowsArgumentException()
    {
        Assert.That(
            () => ChangeHistory.Create(
                "Plant",
                Guid.NewGuid(),
                "Update",
                null,
                null,
                null,
                null,
                Guid.Empty,
                ActorType.User,
                _now),
            Throws.ArgumentException.With.Message.Contains("ChangedBy identifier cannot be empty Guid when provided"));
    }

    [Test]
    public void Create_WithNullChangedBy_SucceedsForBackgroundJobActor()
    {
        var history = ChangeHistory.Create(
            "Plant",
            Guid.NewGuid(),
            "Purge",
            null,
            null,
            null,
            null,
            null,
            ActorType.BackgroundJob,
            _now);

        Assert.Multiple(() =>
        {
            Assert.That(history.ChangedBy, Is.Null);
            Assert.That(history.ActorType, Is.EqualTo(ActorType.BackgroundJob));
        });
    }
}
