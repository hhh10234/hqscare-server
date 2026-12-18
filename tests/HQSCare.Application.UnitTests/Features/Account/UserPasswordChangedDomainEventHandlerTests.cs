using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Account.EventHandlers;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Events;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public class UserPasswordChangedDomainEventHandlerTests
{
    private FakePasswordChangeGateService _passwordChangeGateService;

    [SetUp]
    public void SetUp()
    {
        _passwordChangeGateService = new FakePasswordChangeGateService();
    }

    [Test]
    public async Task Handle_WhenEventReceived_ClearsMustChangePasswordForUser()
    {
        var userId = Guid.NewGuid();
        await _passwordChangeGateService.SetMustChangePasswordAsync(userId);
        Assert.That(await _passwordChangeGateService.MustChangePasswordAsync(userId), Is.True);

        var handler = new UserPasswordChangedDomainEventHandler(_passwordChangeGateService);
        var domainEvent = new UserPasswordChangedDomainEvent(userId, DateTimeOffset.UtcNow);
        var notification = new DomainEventNotification<UserPasswordChangedDomainEvent>(domainEvent);

        await handler.Handle(notification, CancellationToken.None);

        Assert.That(await _passwordChangeGateService.MustChangePasswordAsync(userId), Is.False);
    }
}
