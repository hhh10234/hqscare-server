using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CrossCuttingEntityTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 20, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void Attachment_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Arrange
        var targetEntityId = Guid.NewGuid();
        var uploadedBy = Guid.NewGuid();

        // Act
        var attachment = Attachment.Create(
            "  MemberOrchard  ",
            targetEntityId,
            FileType.Document,
            DocumentKind.ContractDocument,
            "  https://storage.hqscare.com/docs/orchard-cert.pdf  ",
            "  orchard-cert.pdf  ",
            "  application/pdf  ",
            fileSize: 1024,
            uploadedBy: uploadedBy,
            actorType: ActorType.User,
            uploadedAt: _now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(attachment.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(attachment.EntityType, Is.EqualTo("MemberOrchard"));
            Assert.That(attachment.EntityId, Is.EqualTo(targetEntityId));
            Assert.That(attachment.FileType, Is.EqualTo(FileType.Document));
            Assert.That(attachment.DocumentKind, Is.EqualTo(DocumentKind.ContractDocument));
            Assert.That(attachment.FileUrl, Is.EqualTo("https://storage.hqscare.com/docs/orchard-cert.pdf"));
            Assert.That(attachment.FileName, Is.EqualTo("orchard-cert.pdf"));
            Assert.That(attachment.ContentType, Is.EqualTo("application/pdf"));
            Assert.That(attachment.FileSize, Is.EqualTo(1024));
            Assert.That(attachment.UploadedBy, Is.EqualTo(uploadedBy));
            Assert.That(attachment.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(attachment.UploadedAt, Is.EqualTo(_now));
        });
    }

    [Test]
    public void Notification_CreateAndMarkAsRead_ShouldUpdateStateCorrectly()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();

        // Act
        var notification = Notification.Create(
            userId,
            "  InspectionCompleted  ",
            "  Đã hoàn thành kiểm tra thực địa  ",
            _now,
            "MemberOrchard",
            orchardId);

        // Assert 1
        Assert.Multiple(() =>
        {
            Assert.That(notification.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(notification.UserId, Is.EqualTo(userId));
            Assert.That(notification.EventType, Is.EqualTo("InspectionCompleted"));
            Assert.That(notification.Content, Is.EqualTo("Đã hoàn thành kiểm tra thực địa"));
            Assert.That(notification.ReferenceRecordType, Is.EqualTo("MemberOrchard"));
            Assert.That(notification.ReferenceRecordId, Is.EqualTo(orchardId));
            Assert.That(notification.IsRead, Is.False);
            Assert.That(notification.CreatedAt, Is.EqualTo(_now));
        });

        // Act 2
        notification.MarkAsRead();

        // Assert 2
        Assert.That(notification.IsRead, Is.True);
    }

    [Test]
    public void ChangeHistory_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Arrange
        var entityId = Guid.NewGuid();
        var changedBy = Guid.NewGuid();

        // Act
        var history = ChangeHistory.Create(
            "  MemberOrchard  ",
            entityId,
            "  Update  ",
            changedFields: "status",
            oldValues: "{\"status\": \"Inactive\"}",
            newValues: "{\"status\": \"Active\"}",
            reason: "  Kích hoạt vườn  ",
            changedBy: changedBy,
            actorType: ActorType.WorkerToken,
            changedAt: _now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(history.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(history.EntityType, Is.EqualTo("MemberOrchard"));
            Assert.That(history.EntityId, Is.EqualTo(entityId));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.WorkerToken));
            Assert.That(history.ChangedAt, Is.EqualTo(_now));
            Assert.That(history.ChangedBy, Is.EqualTo(changedBy));
            Assert.That(history.OldValues, Is.EqualTo("{\"status\": \"Inactive\"}"));
            Assert.That(history.NewValues, Is.EqualTo("{\"status\": \"Active\"}"));
            Assert.That(history.ChangedFields, Is.EqualTo("status"));
            Assert.That(history.Reason, Is.EqualTo("Kích hoạt vườn"));
        });
    }
}
