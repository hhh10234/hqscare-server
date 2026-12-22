using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class DomainEventDispatchIntegrationTests
{
    public sealed record TestUserUpdatedDomainEvent(Guid UserId, DateTimeOffset OccurredOn) : DomainEvent(OccurredOn);

    public sealed class TestDomainEventTracker
    {
        public List<TestUserUpdatedDomainEvent> HandledEvents { get; } = [];
    }

    public sealed class TestUserUpdatedDomainEventNotificationHandler(TestDomainEventTracker tracker)
        : INotificationHandler<DomainEventNotification<TestUserUpdatedDomainEvent>>
    {
        public Task Handle(DomainEventNotification<TestUserUpdatedDomainEvent> notification, CancellationToken cancellationToken)
        {
            tracker.HandledEvents.Add(notification.DomainEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class DomainEventTestWebApplicationFactory(TestDomainEventTracker tracker)
        : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(tracker);
                services.AddTransient<INotificationHandler<DomainEventNotification<TestUserUpdatedDomainEvent>>, TestUserUpdatedDomainEventNotificationHandler>();
            });
        }
    }

    private DomainEventTestWebApplicationFactory _factory = null!;
    private TestDomainEventTracker _tracker = null!;

    [SetUp]
    public void SetUp()
    {
        _tracker = new TestDomainEventTracker();
        _factory = new DomainEventTestWebApplicationFactory(_tracker);
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task SaveChangesAsync_WhenSuccessful_ShouldDispatchDomainEventsOnlyAfterSave()
    {
        // Arrange
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        var user = User.Create(
            $"user_{Guid.NewGuid():N}"[..15],
            $"domain_event_{Guid.NewGuid():N}@test.com",
            "PasswordHash123!",
            "Domain Event User");
        context.Users.Add(user);
        var initialSave = await uow.SaveChangesAsync(CancellationToken.None);
        Assert.That(initialSave.IsSuccess, Is.True);
        _tracker.HandledEvents.Clear();

        // Act: modify user + add domain event
        user.UpdateProfile("Updated Name", "0901234567");
        var domainEvent = new TestUserUpdatedDomainEvent(user.Id, timeProvider.GetUtcNow());
        user.AddDomainEvent(domainEvent);

        // Before saving: not yet dispatched
        Assert.That(_tracker.HandledEvents, Is.Empty);

        // Save
        var saveResult = await uow.SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.That(saveResult.IsSuccess, Is.True);
        Assert.That(_tracker.HandledEvents, Has.Count.EqualTo(1));
        Assert.That(_tracker.HandledEvents[0].UserId, Is.EqualTo(user.Id));
        Assert.That(_tracker.HandledEvents[0].OccurredOn, Is.EqualTo(domainEvent.OccurredOn));
    }

    [Test]
    public async Task SaveChangesAsync_WhenConcurrencyConflictOccurs_ShouldNotDispatchDomainEvents()
    {
        // Arrange: create user first
        var email = $"domain_event_conflict_{Guid.NewGuid():N}@test.com";
        Guid userId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var setupUow = setupScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var username = $"user_{Guid.NewGuid():N}"[..15];
            var user = User.Create(username, email, "PasswordHash123!", "Conflict User");
            setupContext.Users.Add(user);
            var initialSave = await setupUow.SaveChangesAsync(CancellationToken.None);
            Assert.That(initialSave.IsSuccess, Is.True);
            userId = user.Id;
        }

        _tracker.HandledEvents.Clear();

        // Scope 1: Read user
        using var scope1 = _factory.Services.CreateScope();
        var context1 = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow1 = scope1.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var timeProvider1 = scope1.ServiceProvider.GetRequiredService<TimeProvider>();
        var userScope1 = await context1.Users.FirstAsync(u => u.Id == userId);

        // Scope 2: Read, modify, and save same user (bumps RowVersion)
        using (var scope2 = _factory.Services.CreateScope())
        {
            var context2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var uow2 = scope2.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var userScope2 = await context2.Users.FirstAsync(u => u.Id == userId);
            userScope2.UpdateProfile("Scope 2 Updated Name", null);
            var save2Result = await uow2.SaveChangesAsync(CancellationToken.None);
            Assert.That(save2Result.IsSuccess, Is.True);
        }

        // Scope 1: Modify, AddDomainEvent, and try to save
        userScope1.UpdateProfile("Scope 1 Conflicting Name", null);
        var conflictingEvent = new TestUserUpdatedDomainEvent(userScope1.Id, timeProvider1.GetUtcNow());
        userScope1.AddDomainEvent(conflictingEvent);

        var save1Result = await uow1.SaveChangesAsync(CancellationToken.None);

        // Assert: Save fails with ConcurrencyConflict and domain event is NOT dispatched
        Assert.That(save1Result.IsFailure, Is.True);
        Assert.That(save1Result.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
        Assert.That(_tracker.HandledEvents, Is.Empty);
    }

    [Test]
    public async Task SaveChangesAsync_WhenSaveFailsDueToConcurrencyThenSubsequentSaveSucceeds_ShouldNotDispatchFailedEvent()
    {
        // Arrange: create user first
        var email = $"domain_event_retry_{Guid.NewGuid():N}@test.com";
        Guid userId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var setupUow = setupScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var username = $"user_{Guid.NewGuid():N}"[..15];
            var user = User.Create(username, email, "PasswordHash123!", "Retry User");
            setupContext.Users.Add(user);
            var initialSave = await setupUow.SaveChangesAsync(CancellationToken.None);
            Assert.That(initialSave.IsSuccess, Is.True);
            userId = user.Id;
        }

        _tracker.HandledEvents.Clear();

        // Scope 1: Read user
        using var scope1 = _factory.Services.CreateScope();
        var context1 = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow1 = scope1.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var timeProvider1 = scope1.ServiceProvider.GetRequiredService<TimeProvider>();
        var userScope1 = await context1.Users.FirstAsync(u => u.Id == userId);

        // Scope 2: Read, modify, and save same user (bumps RowVersion in DB)
        using (var scope2 = _factory.Services.CreateScope())
        {
            var context2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var uow2 = scope2.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var userScope2 = await context2.Users.FirstAsync(u => u.Id == userId);
            userScope2.UpdateProfile("Scope 2 Updated Name", null);
            var save2Result = await uow2.SaveChangesAsync(CancellationToken.None);
            Assert.That(save2Result.IsSuccess, Is.True);
        }

        // Scope 1: First save attempt - modify, AddDomainEvent, and try to save -> fails with ConcurrencyConflict
        userScope1.UpdateProfile("Scope 1 Conflicting Name", null);
        var failedEvent = new TestUserUpdatedDomainEvent(userScope1.Id, timeProvider1.GetUtcNow());
        userScope1.AddDomainEvent(failedEvent);

        var firstSaveResult = await uow1.SaveChangesAsync(CancellationToken.None);
        Assert.That(firstSaveResult.IsFailure, Is.True);
        Assert.That(firstSaveResult.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
        Assert.That(_tracker.HandledEvents, Is.Empty);

        // Scope 1: Clear change tracker, re-read latest user from DB, modify and save successfully
        context1.ChangeTracker.Clear();
        var reloadedUser = await context1.Users.FirstAsync(u => u.Id == userId);
        reloadedUser.UpdateProfile("Scope 1 Resolved Name", null);

        var secondSaveResult = await uow1.SaveChangesAsync(CancellationToken.None);
        Assert.That(secondSaveResult.IsSuccess, Is.True);

        // Assert: Handler must NOT receive the event from the failed save!
        Assert.That(_tracker.HandledEvents, Is.Empty);
    }

    [Test]
    public async Task SaveChangesAsync_WhenSaveThrowsInterceptorExceptionThenSubsequentSaveSucceeds_ShouldNotDispatchFailedEvent()
    {
        // Arrange: create user first
        var email = $"domain_event_guard_{Guid.NewGuid():N}@test.com";
        Guid userId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var setupUow = setupScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var username = $"user_{Guid.NewGuid():N}"[..15];
            var user = User.Create(username, email, "PasswordHash123!", "Guard User");
            setupContext.Users.Add(user);
            var initialSave = await setupUow.SaveChangesAsync(CancellationToken.None);
            Assert.That(initialSave.IsSuccess, Is.True);
            userId = user.Id;
        }

        _tracker.HandledEvents.Clear();

        // Scope 1: Read user, add domain event, directly call Remove (violating soft delete guard)
        using var scope1 = _factory.Services.CreateScope();
        var context1 = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow1 = scope1.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var timeProvider1 = scope1.ServiceProvider.GetRequiredService<TimeProvider>();
        var userScope1 = await context1.Users.FirstAsync(u => u.Id == userId);

        userScope1.UpdateProfile("User Before Remove", null);
        var failedEvent = new TestUserUpdatedDomainEvent(userScope1.Id, timeProvider1.GetUtcNow());
        userScope1.AddDomainEvent(failedEvent);

        context1.Users.Remove(userScope1);

        // First save attempt throws InvalidOperationException from SoftDeleteGuardInterceptor
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await uow1.SaveChangesAsync(CancellationToken.None));
        Assert.That(_tracker.HandledEvents, Is.Empty);

        // Scope 1: Clear change tracker, re-read user from DB, update profile and save successfully
        context1.ChangeTracker.Clear();
        var reloadedUser = await context1.Users.FirstAsync(u => u.Id == userId);
        reloadedUser.UpdateProfile("User Successfully Updated", null);

        var secondSaveResult = await uow1.SaveChangesAsync(CancellationToken.None);
        Assert.That(secondSaveResult.IsSuccess, Is.True);

        // Assert: Handler must NOT receive the event from the rejected save!
        Assert.That(_tracker.HandledEvents, Is.Empty);
    }
}
