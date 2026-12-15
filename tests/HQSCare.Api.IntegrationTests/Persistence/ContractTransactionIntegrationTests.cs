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
public class ContractTransactionIntegrationTests
{
    public sealed record ContractTestEvent(Guid UserId, DateTimeOffset OccurredOn) : DomainEvent(OccurredOn);

    public sealed class EventTracker
    {
        public List<Guid> UserIds { get; } = [];
        public bool FailDispatch { get; set; }
    }

    public sealed class ContractTestNotificationHandler(EventTracker tracker) : INotificationHandler<DomainEventNotification<ContractTestEvent>>
    {
        public Task Handle(DomainEventNotification<ContractTestEvent> notification, CancellationToken cancellationToken)
        {
            if (tracker.FailDispatch)
            {
                throw new InvalidOperationException("Injected subscriber failure after commit.");
            }
            tracker.UserIds.Add(notification.DomainEvent.UserId);
            return Task.CompletedTask;
        }
    }

    private sealed class Factory(EventTracker tracker) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(tracker);
                services.AddTransient<INotificationHandler<DomainEventNotification<ContractTestEvent>>, ContractTestNotificationHandler>();
            });
        }
    }

    private Factory _factory = null!;
    private EventTracker _tracker = null!;

    [SetUp]
    public void SetUp()
    {
        _tracker = new EventTracker();
        _factory = new Factory(_tracker);
    }

    [TearDown]
    public async Task TearDownAsync() => await _factory.DisposeAsync();

    [Test]
    public async Task ExplicitTransaction_EventDispatch_WaitsForCommit()
    {
        using var services = _factory.Services.CreateScope();
        var context = services.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = services.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var uow = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var clock = services.ServiceProvider.GetRequiredService<TimeProvider>();
        var acquired = await manager.BeginAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.That(acquired.IsSuccess, Is.True);
        await using var transaction = acquired.Value;
        var user = NewUser();
        user.AddDomainEvent(new ContractTestEvent(user.Id, clock.GetUtcNow()));
        context.Users.Add(user);
        var saved = await uow.SaveChangesAsync(CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(saved.IsSuccess, Is.True);
            Assert.That(_tracker.UserIds, Is.Empty);
        });
        await transaction.CommitAsync(CancellationToken.None);
        Assert.That(_tracker.UserIds, Is.EqualTo(new[] { user.Id }));
        using var read = _factory.Services.CreateScope();
        var readContext = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await readContext.Users.AsNoTracking().AnyAsync(x => x.Id == user.Id), Is.True);
    }

    [Test]
    public async Task ExplicitTransaction_Rollback_DiscardsEventsAndDoesNotLeakIntoNextSave()
    {
        using var services = _factory.Services.CreateScope();
        var context = services.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = services.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var uow = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var clock = services.ServiceProvider.GetRequiredService<TimeProvider>();
        var user = NewUser();
        var acquired = await manager.BeginAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.That(acquired.IsSuccess, Is.True);
        await using (var transaction = acquired.Value)
        {
            user.AddDomainEvent(new ContractTestEvent(user.Id, clock.GetUtcNow()));
            context.Users.Add(user);
            Assert.That((await uow.SaveChangesAsync(CancellationToken.None)).IsSuccess, Is.True);
            await transaction.RollbackAsync(CancellationToken.None);
        }
        context.ChangeTracker.Clear();
        var nextUser = NewUser();
        nextUser.AddDomainEvent(new ContractTestEvent(nextUser.Id, clock.GetUtcNow()));
        context.Users.Add(nextUser);
        Assert.That((await uow.SaveChangesAsync(CancellationToken.None)).IsSuccess, Is.True);
        Assert.That(_tracker.UserIds, Is.EqualTo(new[] { nextUser.Id }));
        using var read = _factory.Services.CreateScope();
        var readContext = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await readContext.Users.AsNoTracking().AnyAsync(x => x.Id == user.Id), Is.False);
    }

    [Test]
    public async Task BeginAsync_HeldLock_ReturnsConflictAndReleasesFailedTransaction()
    {
        var contractId = Guid.NewGuid();
        using var first = _factory.Services.CreateScope();
        using var second = _factory.Services.CreateScope();
        var firstManager = first.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var secondManager = second.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var acquired = await firstManager.BeginAsync(contractId, CancellationToken.None);
        Assert.That(acquired.IsSuccess, Is.True);
        await using var transaction = acquired.Value;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var blocked = await secondManager.BeginAsync(contractId, deadline.Token);
        Assert.Multiple(() =>
        {
            Assert.That(blocked.IsFailure, Is.True);
            Assert.That(blocked.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(second.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.CurrentTransaction, Is.Null);
        });
        await transaction.RollbackAsync(CancellationToken.None);
        var retried = await secondManager.BeginAsync(contractId, deadline.Token);
        Assert.That(retried.IsSuccess, Is.True);
        await using var retryScope = retried.Value;
        await retryScope.RollbackAsync(CancellationToken.None);
    }

    [Test]
    public async Task BeginAsync_DifferentContracts_AcquiresIndependentLocks()
    {
        using var first = _factory.Services.CreateScope();
        using var second = _factory.Services.CreateScope();
        var firstManager = first.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var secondManager = second.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var acquired = await firstManager.BeginAsync(Guid.NewGuid(), deadline.Token);
        Assert.That(acquired.IsSuccess, Is.True);
        await using var firstTransaction = acquired.Value;
        var independent = await secondManager.BeginAsync(Guid.NewGuid(), deadline.Token);
        Assert.That(independent.IsSuccess, Is.True);
        await using var secondTransaction = independent.Value;
        await secondTransaction.CommitAsync(deadline.Token);
        await firstTransaction.RollbackAsync(CancellationToken.None);
    }

    [Test]
    public async Task ExplicitTransaction_CommitFailure_DiscardsEventsAndRollsBackSql()
    {
        using var services = _factory.Services.CreateScope();
        var context = services.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = services.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var uow = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var clock = services.ServiceProvider.GetRequiredService<TimeProvider>();
        var acquired = await manager.BeginAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.That(acquired.IsSuccess, Is.True);
        var user = NewUser();
        await using (var transaction = acquired.Value)
        {
            user.AddDomainEvent(new ContractTestEvent(user.Id, clock.GetUtcNow()));
            context.Users.Add(user);
            Assert.That((await uow.SaveChangesAsync(CancellationToken.None)).IsSuccess, Is.True);
            _factory.PublicationInterceptor.OnTransactionCommittingAsync = _ =>
                throw new InvalidOperationException("Injected failure before SQL commit.");
            try
            {
                Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync(CancellationToken.None));
                await transaction.RollbackAsync(CancellationToken.None);
            }
            finally
            {
                _factory.PublicationInterceptor.OnTransactionCommittingAsync = null;
            }
        }
        Assert.That(_tracker.UserIds, Is.Empty);
        using var read = _factory.Services.CreateScope();
        var readContext = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await readContext.Users.AsNoTracking().AnyAsync(x => x.Id == user.Id), Is.False);
    }

    [Test]
    public async Task BeginAsync_CanceledLockWait_DoesNotLeaveAnActiveTransaction()
    {
        var contractId = Guid.NewGuid();
        using var first = _factory.Services.CreateScope();
        using var second = _factory.Services.CreateScope();
        var firstManager = first.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var secondManager = second.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var acquired = await firstManager.BeginAsync(contractId, CancellationToken.None);
        Assert.That(acquired.IsSuccess, Is.True);
        await using var transaction = acquired.Value;
        using var canceled = new CancellationTokenSource();
        var waiting = secondManager.BeginAsync(contractId, canceled.Token);
        await canceled.CancelAsync();
        try
        {
            await waiting;
            Assert.Fail("The canceled lock request must not succeed.");
        }
        catch (OperationCanceledException)
        {
            Assert.That(canceled.IsCancellationRequested, Is.True);
        }
        Assert.That(second.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.CurrentTransaction, Is.Null);
        await transaction.RollbackAsync(CancellationToken.None);
    }

    [Test]
    public async Task ExplicitTransaction_PostCommitSubscriberFailure_PreservesCommittedRow()
    {
        using var services = _factory.Services.CreateScope();
        var context = services.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = services.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var uow = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var clock = services.ServiceProvider.GetRequiredService<TimeProvider>();
        var acquired = await manager.BeginAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.That(acquired.IsSuccess, Is.True);
        var user = NewUser();
        await using (var transaction = acquired.Value)
        {
            user.AddDomainEvent(new ContractTestEvent(user.Id, clock.GetUtcNow()));
            context.Users.Add(user);
            Assert.That((await uow.SaveChangesAsync(CancellationToken.None)).IsSuccess, Is.True);
            _tracker.FailDispatch = true;
            try
            {
                var exception = Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync(CancellationToken.None));
                Assert.Multiple(() =>
                {
                    Assert.That(exception!.Message, Is.EqualTo("Injected subscriber failure after commit."));
                    Assert.That(transaction.IsCommitted, Is.True);
                });
                await transaction.RollbackAsync(CancellationToken.None);
            }
            finally
            {
                _tracker.FailDispatch = false;
            }
        }
        using var read = _factory.Services.CreateScope();
        var readContext = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await readContext.Users.AsNoTracking().AnyAsync(x => x.Id == user.Id), Is.True);
        var nextUser = NewUser();
        nextUser.AddDomainEvent(new ContractTestEvent(nextUser.Id, clock.GetUtcNow()));
        context.Users.Add(nextUser);
        Assert.That((await uow.SaveChangesAsync(CancellationToken.None)).IsSuccess, Is.True);
        Assert.That(_tracker.UserIds, Is.EqualTo(new[] { nextUser.Id }));
    }

    [Test]
    public async Task ExplicitTransaction_FailedSave_DoesNotLeakPendingEvents()
    {
        using var services = _factory.Services.CreateScope();
        var context = services.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = services.ServiceProvider.GetRequiredService<IContractTransactionManager>();
        var uow = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var clock = services.ServiceProvider.GetRequiredService<TimeProvider>();
        var acquired = await manager.BeginAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.That(acquired.IsSuccess, Is.True);
        var invalidUser = User.Create(new string('x', 500), $"bad_tx_{Guid.NewGuid():N}@test.com", "TestHash", "Invalid User");
        await using (var transaction = acquired.Value)
        {
            invalidUser.AddDomainEvent(new ContractTestEvent(invalidUser.Id, clock.GetUtcNow()));
            context.Users.Add(invalidUser);
            Assert.ThrowsAsync<DbUpdateException>(() => uow.SaveChangesAsync(CancellationToken.None));
            await transaction.RollbackAsync(CancellationToken.None);
        }
        context.ChangeTracker.Clear();
        var nextUser = NewUser();
        nextUser.AddDomainEvent(new ContractTestEvent(nextUser.Id, clock.GetUtcNow()));
        context.Users.Add(nextUser);
        Assert.That((await uow.SaveChangesAsync(CancellationToken.None)).IsSuccess, Is.True);
        Assert.That(_tracker.UserIds, Is.EqualTo(new[] { nextUser.Id }));
        using var read = _factory.Services.CreateScope();
        var readContext = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Multiple(() =>
        {
            Assert.That(_tracker.UserIds, Does.Not.Contain(invalidUser.Id));
            Assert.That(_tracker.UserIds, Has.Count.EqualTo(1));
        });
        Assert.That(await readContext.Users.AsNoTracking().AnyAsync(x => x.Id == invalidUser.Id), Is.False);
        Assert.That(await readContext.Users.AsNoTracking().AnyAsync(x => x.Id == nextUser.Id), Is.True);
    }

    private static User NewUser() => User.Create(
        $"u{Guid.NewGuid():N}"[..15],
        $"contract_tx_{Guid.NewGuid():N}@test.com",
        "TestPasswordHash123!",
        "Contract Transaction User");
}
