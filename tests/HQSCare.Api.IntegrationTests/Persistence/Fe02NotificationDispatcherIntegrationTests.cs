using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
[NonParallelizable]
public class Fe02NotificationDispatcherIntegrationTests
{
    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = TimeProvider.System.GetUtcNow();
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class ExpireAfterSave(MutableClock clock) : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public override ValueTask<int> SavedChangesAsync(Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesCompletedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (Enabled) { clock.Now = clock.Now.AddMinutes(1); Enabled = false; }
            return ValueTask.FromResult(result);
        }
    }
    private sealed class ExpiryFactory(MutableClock clock) : CustomWebApplicationFactory(timeProvider: clock)
    {
        public ExpireAfterSave Fault { get; } = new(clock);
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(Fault));
        }
    }

    [Test]
    public async Task Dispatch_LeaseExpiresAfterSave_RollsBackBatchAndRecovers()
    {
        var clock = new MutableClock();
        await using var factory = new ExpiryFactory(clock);
        using var client = factory.CreateClient();
        var (_, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
        var eventId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        using (var seed = factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
                VALUES ({eventId},{"DeliveryRecorded"},{targetId},{actor},{clock.Now},{"Pending"},{0L});
                INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status) VALUES ({eventId},{actor},{"Pending"});
                """);
        }
        var lease = await ClaimTargetAsync(factory, eventId);
        factory.Fault.Enabled = true;
        using (var process = factory.Services.CreateScope())
        {
            Assert.That(await process.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(lease, CancellationToken.None), Is.Null);
        }
        using (var verify = factory.Services.CreateScope())
        {
            var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Notifications.AnyAsync(n => n.ReferenceRecordId == targetId), Is.False);
            Assert.That(await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId} AND Status='Pending' AND NotificationId IS NULL").SingleAsync(), Is.EqualTo(1));
        }
        var recovered = await ClaimTargetAsync(factory, eventId);
        Assert.That(recovered.Generation, Is.GreaterThan(lease.Generation));
        using var recovery = factory.Services.CreateScope();
        var result = await recovery.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(recovered, CancellationToken.None);
        Assert.That(result!.Delivered, Is.EqualTo(1));
        Assert.That(await recovery.ServiceProvider.GetRequiredService<ApplicationDbContext>().Notifications.CountAsync(n => n.ReferenceRecordId == targetId), Is.EqualTo(1));
    }

    // 2026-11-25 smoke run: AllocationPreviewService commits a Serializable transaction; SQL Server keeps that isolation level
    // on the session (also across connection-pool reuse), and the worker's READPAST claim then failed with error 650.
    [Test]
    public async Task Dispatch_SessionLeftSerializable_StillClaimsAndProcesses()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
        var eventId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
            VALUES ({eventId},{"DeliveryRecorded"},{targetId},{actor},{TimeProvider.System.GetUtcNow()},{"Pending"},{0L});
            INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status) VALUES ({eventId},{actor},{"Pending"});
            """);
        await db.Database.OpenConnectionAsync();
        await using (var serializable = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable))
        {
            await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs").SingleAsync();
            await serializable.CommitAsync();
        }
        var dispatcher = scope.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>();
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            var lease = await dispatcher.ClaimAsync(Guid.NewGuid(), CancellationToken.None);
            Assert.That(lease, Is.Not.Null, "The target event must remain claimable in the bounded QA queue.");
            var result = await dispatcher.ProcessAsync(lease!, CancellationToken.None);
            if (lease!.EventId != eventId) { continue; }
            Assert.That(result!.Delivered, Is.EqualTo(1));
            Assert.That(await db.Notifications.CountAsync(n => n.ReferenceRecordId == targetId), Is.EqualTo(1));
            return;
        }
        throw new AssertionException("The target event was not found within the bounded QA queue.");
    }

    private static async Task<Fe02NotificationLease> ClaimTargetAsync(CustomWebApplicationFactory factory, Guid eventId)
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            using var scope = factory.Services.CreateScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>();
            var lease = await dispatcher.ClaimAsync(Guid.NewGuid(), CancellationToken.None);
            Assert.That(lease, Is.Not.Null, "The target event must remain claimable in the bounded QA queue.");
            if (lease!.EventId == eventId) { return lease; }
            await dispatcher.ProcessAsync(lease, CancellationToken.None);
        }
        throw new AssertionException("The target event was not found within the bounded QA queue.");
    }

    [Test]
    public async Task Dispatch_MoreRecipientsThanOneBatch_CompletesAcrossBatchesWithOneNotificationEach()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
        var eventId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var recipients = new List<Guid>();
        using (var seed = factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 130; i++)
            {
                var suffix = Guid.NewGuid().ToString("N")[..12];
                var user = HQSCare.Domain.Entities.User.Create($"batch_{suffix}", $"batch_{suffix}@hqscare.test", "not-a-login-hash",
                    $"Batch Recipient {i}", null, role: HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
                db.Users.Add(user);
                recipients.Add(user.Id);
            }
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
                VALUES ({eventId},{"DeliveryRecorded"},{targetId},{actor},{TimeProvider.System.GetUtcNow()},{"Pending"},{0L});
                """);
            foreach (var recipient in recipients)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status) VALUES ({eventId},{recipient},{"Pending"})");
            }
        }
        var batches = 0;
        Fe02NotificationBatchResult? last = null;
        while (batches < 5)
        {
            var lease = await ClaimTargetAsync(factory, eventId);
            using var process = factory.Services.CreateScope();
            last = await process.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(lease, CancellationToken.None);
            Assert.That(last, Is.Not.Null);
            batches++;
            if (last!.Completed) { break; }
        }
        Assert.That(batches, Is.EqualTo(2), "130 recipients need exactly two batches of at most 100.");
        using var verify = factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var jobStatus = await verifyDb.Database.SqlQuery<string>(
            $"SELECT Status AS [Value] FROM Fe02NotificationJobs WHERE EventId={eventId}").SingleAsync();
        var delivered = await verifyDb.Database.SqlQuery<int>(
            $"SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId} AND Status='Delivered'").SingleAsync();
        var notifications = await verifyDb.Notifications.CountAsync(n => n.ReferenceRecordId == targetId);
        var distinctUsers = await verifyDb.Notifications.Where(n => n.ReferenceRecordId == targetId)
            .Select(n => n.UserId).Distinct().CountAsync();
        Assert.Multiple(() =>
        {
            Assert.That(jobStatus, Is.EqualTo("Completed"));
            Assert.That(delivered, Is.EqualTo(130));
            Assert.That(notifications, Is.EqualTo(130));
            Assert.That(distinctUsers, Is.EqualTo(130), "No recipient may receive a duplicate across batches.");
        });
    }

    [Test]
    public async Task Dispatch_InactiveSnapshottedRecipient_IsSkippedWithoutAddingNewUsers()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
        var (_, _, _, _, removed) = await client.CreateAndLoginUserAsync(factory, HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
        var (_, _, _, _, later) = await client.CreateAndLoginUserAsync(factory, HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
        var eventId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        using (var setup = factory.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var now = TimeProvider.System.GetUtcNow();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
                VALUES ({eventId},{"DeliveryRecorded"},{targetId},{actor},{now},{"Pending"},{0L});
                INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status) VALUES ({eventId},{removed},{"Pending"});
                """);
            await db.Users.Where(u => u.Id == removed).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        }
        var lease = await ClaimTargetAsync(factory, eventId);
        using var process = factory.Services.CreateScope();
        var result = await process.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(lease, CancellationToken.None);
        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Delivered, Is.Zero);
        Assert.That(result.Skipped, Is.EqualTo(1));
        var verify = process.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verify.Notifications.AnyAsync(n => n.ReferenceRecordId == targetId), Is.False);
        Assert.That(await verify.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId} AND RecipientId={later}").SingleAsync(), Is.Zero);
        Assert.That(await verify.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId} AND Status='Skipped'").SingleAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Dispatch_ExpiredLeaseFenced_RetryDoesNotDuplicateNotification()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, HQSCare.Domain.Constants.Roles.CooperativeRepresentative);
        var eventId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        using (var seed = factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var now = TimeProvider.System.GetUtcNow();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
                VALUES ({eventId},{"DeliveryRecorded"},{targetId},{actor},{now},{"Pending"},{0L});
                INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status) VALUES ({eventId},{actor},{"Pending"});
                """);
        }
        Fe02NotificationLease first;
        using (var scope = factory.Services.CreateScope())
        {
            first = await ClaimTargetAsync(factory, eventId);
            Assert.That(first.EventId, Is.EqualTo(eventId));
        }
        using (var expire = factory.Services.CreateScope())
        {
            var db = expire.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var past = TimeProvider.System.GetUtcNow().AddMinutes(-1);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Fe02NotificationJobs SET LeaseExpiresAt={past} WHERE EventId={eventId}");
        }
        Fe02NotificationLease second;
        using (var reclaim = factory.Services.CreateScope())
        {
            second = await ClaimTargetAsync(factory, eventId);
            Assert.That(second.Generation, Is.GreaterThan(first.Generation));
        }
        using (var fenced = factory.Services.CreateScope())
        {
            Assert.That(await fenced.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(first, CancellationToken.None), Is.Null);
        }
        using (var process = factory.Services.CreateScope())
        using (var competing = factory.Services.CreateScope())
        {
            var results = await Task.WhenAll(
                process.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(second, CancellationToken.None),
                competing.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(second, CancellationToken.None));
            Assert.That(results.Count(r => r is not null), Is.EqualTo(1), "Only one fenced processor may commit a batch.");
            var result = results.Single(r => r is not null)!;
            Assert.That(result.Delivered, Is.EqualTo(1));
            Assert.That(result.Completed, Is.True);
        }
        using (var retry = factory.Services.CreateScope())
        {
            Assert.That(await retry.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>().ProcessAsync(second, CancellationToken.None), Is.Null);
            var db = retry.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Notifications.CountAsync(n => n.ReferenceRecordId == targetId && n.UserId == actor), Is.EqualTo(1));
            Assert.That(await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId} AND Status='Delivered'").SingleAsync(), Is.EqualTo(1));
        }
    }
}
