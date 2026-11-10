using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.EventHandlers;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Events;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class OrchardOwnerAccessResetDomainEventHandlerTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task Handle_AfterCommittedReset_ClearsLockAndFailureCounterForTargetOnly(bool locked)
    {
        var attempts = new FakeLoginAttemptService();
        attempts.FailCounts["owner"] = 4;
        attempts.FailCounts["other_owner"] = 3;
        attempts.LockedUsernames.Add("other_owner");
        if (locked)
        {
            attempts.LockedUsernames.Add("owner");
        }

        var handler = new OrchardOwnerAccessResetDomainEventHandler(attempts);
        var notification = new DomainEventNotification<OrchardOwnerAccessResetDomainEvent>(
            new OrchardOwnerAccessResetDomainEvent("owner", new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.Zero)));

        await handler.Handle(notification, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(attempts.LockedUsernames, Does.Not.Contain("owner"));
            Assert.That(attempts.FailCounts.ContainsKey("owner"), Is.False);
            Assert.That(attempts.LockedUsernames, Does.Contain("other_owner"));
            Assert.That(attempts.FailCounts["other_owner"], Is.EqualTo(3));
        });
    }

    [Test]
    public void Handle_WhenCancelled_DoesNotClearLock()
    {
        var attempts = new FakeLoginAttemptService();
        attempts.LockedUsernames.Add("owner");
        var handler = new OrchardOwnerAccessResetDomainEventHandler(attempts);
        var notification = new DomainEventNotification<OrchardOwnerAccessResetDomainEvent>(
            new OrchardOwnerAccessResetDomainEvent("owner", new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.Zero)));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(async () => await handler.Handle(notification, cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(attempts.LockedUsernames, Does.Contain("owner"));
    }
}
